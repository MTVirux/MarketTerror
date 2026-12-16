// <copyright file="ShoppingListBulkAdd.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Services
{
  using System;
  using System.Collections.Generic;
  using System.Diagnostics;
  using System.Diagnostics.CodeAnalysis;
  using System.Linq;
  using System.Net.Http;
  using System.Text.Json;
  using System.Threading;
  using System.Threading.Tasks;
  using Dalamud.Plugin.Services;
  using Lumina.Excel.Sheets;
  using MarketTerror.Helpers;
  using MarketTerror.Models.ShoppingList;

  /// <summary>
  /// Prices the buy list against Universalis, one market and item at a time, and adds whole categories
  /// to it.
  /// </summary>
  /// <remarks>
  /// Only one job runs at a time. Entries are grouped by the market they shop in, and one item of one
  /// market is the unit of work: it is asked for on every target that market reaches before any entry
  /// under it is resolved, so an entry chooses out of the whole scope rather than out of whichever part
  /// answered first. Each answer is revealed over the time the next one is expected to take, so the
  /// progress line climbs steadily instead of jumping.
  /// <para>
  /// A pair that could not be fetched from every target is not resolved at all: its entries keep the
  /// listings they had, are marked with why, and the job lists it in <see cref="Problems"/>.
  /// </para>
  /// </remarks>
  public sealed class ShoppingListBulkAdd : IDisposable
  {
    /// <summary>
    /// The pause between two requests. Universalis documents no rate limit, so this is a courtesy margin.
    /// </summary>
    private const int RequestDelayMilliseconds = 1000;

    /// <summary>
    /// How many listings an entry is resolved against. More than a market board can show in one go.
    /// </summary>
    private const int ListingsPerRequest = 100;

    private readonly MarketTerrorPlugin plugin;

    /// <summary>
    /// One item per priced market and item pair, in query order, null when the pair has no entry to show.
    /// </summary>
    private readonly Queue<ListingEntry?> pendingReveal = new Queue<ListingEntry?>();

    /// <summary>
    /// One line per item the current or last job could not price. Only touched on the framework thread.
    /// </summary>
    private readonly List<string> problems = new List<string>();

    private double revealPerMillisecond;

    private DateTime lastRevealUtc;

    private CancellationTokenSource? cancellation;

    private Task? job;

    private bool isDisposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShoppingListBulkAdd"/> class.
    /// </summary>
    /// <param name="plugin">The plugin instance.</param>
    public ShoppingListBulkAdd(MarketTerrorPlugin plugin)
    {
      this.plugin = plugin ?? throw new ArgumentNullException(nameof(plugin));

      this.plugin.Framework.Update += this.HandleFrameworkUpdateEvent;
    }

    /// <summary>
    /// Gets the name of the category being added.
    /// </summary>
    public string CategoryName { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the number of market and item pairs priced so far.
    /// </summary>
    public int Counted { get; private set; }

    /// <summary>
    /// Gets the number of market and item pairs the running job started with.
    /// </summary>
    /// <remarks>An item on the list twice under two markets is two of them, since it costs two fetches.</remarks>
    public int Total { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a job is still running or still has answers left to show.
    /// </summary>
    public bool IsRunning => this.job is { IsCompleted: false } || this.pendingReveal.Count > 0;

    /// <summary>
    /// Gets what the current or last job could not price, one "item: reason" line per item.
    /// </summary>
    /// <remarks>Read on the framework thread only. Emptied when the next job starts.</remarks>
    public IReadOnlyList<string> Problems => this.problems;

    /// <summary>
    /// Forgets the problems the last job ran into. The entries keep their own marks until they are priced.
    /// </summary>
    public void DismissProblems()
    {
      this.problems.Clear();
    }

    /// <summary>
    /// Starts adding a category to the buy list, unless a job is already running.
    /// </summary>
    /// <param name="categoryName">The name of the category, shown while the job runs.</param>
    /// <param name="items">The items to add.</param>
    /// <param name="scope">The market the new entries shop in.</param>
    public void Start(string categoryName, IReadOnlyList<Item> items, ListingScope scope)
    {
      ArgumentNullException.ThrowIfNull(items);
      ArgumentNullException.ThrowIfNull(scope);

      if (this.IsRunning || items.Count == 0)
      {
        return;
      }

      this.plugin.ShoppingList.AddLowestRange(items, scope);

      var ids = items.Select(i => i.RowId).ToHashSet();

      // An item that already had an entry in this scope was left alone by the add, and is priced
      // along with the new ones rather than being the one row the category leaves stale.
      this.StartJob(
        categoryName,
        this.plugin.ShoppingList.InScope(scope)
          .Where(e => e.Kind == ListingKind.Lowest && ids.Contains(e.SourceItem.RowId))
          .ToArray());
    }

    /// <summary>
    /// Starts pricing entries again, unless a job is already running.
    /// </summary>
    /// <param name="entries">The entries to price again.</param>
    /// <param name="label">What to call the job while it runs, or null for the whole list.</param>
    /// <param name="includeSalesTax">Whether the prices have the gil sales tax folded in, or null to go by the settings.</param>
    /// <param name="finished">
    /// Called once on the framework thread when the job ends, with true when it got through every entry
    /// and false when it was cancelled or stopped on an error. An entry it got through can still have
    /// failed to price; that one carries a <see cref="ListingEntry.RefreshError"/>. Never called when no
    /// job was started.
    /// </param>
    /// <returns>
    /// True when a job was started. False when one is already running, nothing was passed, or none of
    /// the entries has a market that can be priced, which is then listed in <see cref="Problems"/>.
    /// </returns>
    public bool StartRefresh(IEnumerable<ListingEntry> entries, string? label = null, bool? includeSalesTax = null, Action<bool>? finished = null)
    {
      ArgumentNullException.ThrowIfNull(entries);

      return this.StartJob(label ?? "the shopping list", entries.ToArray(), includeSalesTax, finished);
    }

    /// <summary>
    /// Files entries under another market and prices them there, unless a pricing job or a buy run is going.
    /// </summary>
    /// <param name="entries">The entries to move. The ones that cannot go there stay where they are.</param>
    /// <param name="scope">The market to file them under.</param>
    /// <returns>How many entries moved.</returns>
    /// <remarks>
    /// An entry shops in the market it was filed under, whatever the scope picker names later, so this is
    /// how entries filed before the picker moved come to shop where it points now. Nothing moves on its
    /// own, since a list can shop in several markets on purpose.
    /// </remarks>
    public int StartMove(IEnumerable<ListingEntry> entries, ListingScope scope)
    {
      ArgumentNullException.ThrowIfNull(entries);
      ArgumentNullException.ThrowIfNull(scope);

      // A buy run holds on to the entries it is working through, so they keep their market until it ends.
      if (this.IsRunning || this.plugin.ShoppingListBuyer.IsRunning)
      {
        return 0;
      }

      var moved = this.plugin.ShoppingList.MoveTo(entries, scope);

      if (moved.Count > 0)
      {
        this.StartJob(scope.Display(this.plugin.WorldCatalogue), moved.ToArray());
      }

      return moved.Count;
    }

    /// <summary>
    /// Stops the running job. The entries already priced keep what they were priced at.
    /// </summary>
    public void Cancel()
    {
      this.cancellation?.Cancel();
      this.pendingReveal.Clear();
      this.plugin.ShoppingList.ClearRefreshing();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
      if (this.isDisposed)
      {
        return;
      }

      this.plugin.Framework.Update -= this.HandleFrameworkUpdateEvent;
      this.cancellation?.Cancel();
      this.cancellation?.Dispose();
      this.cancellation = null;
      this.isDisposed = true;
    }

    /// <summary>
    /// Works out which qualities of a listing the request has to come back with.
    /// </summary>
    /// <param name="entries">Every entry buying one item in one market, at least one of them.</param>
    /// <returns>True for high quality only, false for normal quality only, null for both.</returns>
    /// <remarks>
    /// Universalis filters per request and the whole pair shares one, so a quality can only be left out
    /// when no entry priced off the answer would take it. An entry with no conditions on it buys
    /// whatever is cheapest, so it wants both.
    /// </remarks>
    private static bool? QualityAsked(ListingEntry[] entries)
    {
      if (entries.Length == 0)
      {
        return null;
      }

      if (entries.All(e => e.EffectiveQuality == QualityFilter.HqOnly))
      {
        return true;
      }

      if (entries.All(e => e.EffectiveQuality == QualityFilter.NqOnly))
      {
        return false;
      }

      return null;
    }

    private bool StartJob(string label, ListingEntry[] entries, bool? includeSalesTax = null, Action<bool>? finished = null)
    {
      if (this.IsRunning || entries.Length == 0)
      {
        return false;
      }

      var catalogue = this.plugin.WorldCatalogue;

      var byScope = entries
        .GroupBy(e => e.Scope)
        .Select(g => (
          Targets: g.Key.Targets(catalogue).ToArray(),
          Items: g.Select(e => e.SourceItem.RowId).Distinct().ToArray(),
          Entries: g.ToArray()))
        .ToArray();

      var groups = byScope.Where(g => g.Targets.Length > 0).ToArray();

      this.problems.Clear();
      this.CategoryName = label;

      // A scope whose anchor world is not in the catalogue has nowhere to ask, so its entries are left
      // out rather than being marked as waiting for an answer that never comes - and say so, rather
      // than quietly keeping whatever they showed before.
      foreach (var entry in byScope.Where(g => g.Targets.Length == 0).SelectMany(g => g.Entries))
      {
        var reason = entry.Scope.AnchorWorld.Length == 0
          ? "its market has no world to price around"
          : $"its market is anchored on {entry.Scope.AnchorWorld}, which is not a world the plugin knows";

        entry.MarkRefreshFailed(reason);
        this.AddProblem(entry, reason);
      }

      if (groups.Length == 0)
      {
        return false;
      }

      this.cancellation?.Dispose();
      this.cancellation = new CancellationTokenSource();

      var token = this.cancellation.Token;
      var touched = new HashSet<ListingEntry>(groups.SelectMany(g => g.Entries));

      this.plugin.ShoppingList.ClearOutcomes(touched.Contains);
      this.plugin.ShoppingList.MarkRefreshing(touched);

      this.Counted = 0;
      this.Total = groups.Sum(g => g.Items.Length);
      this.lastRevealUtc = DateTime.UtcNow;

      // Not handed the token: a job cancelled before it got going still has to run far enough to say it ended.
      this.job = Task.Run(() => this.Run(groups, includeSalesTax, finished, token));
      return true;
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whoever started the job has to hear that it ended, however it ended")]
    private async Task Run((string[] Targets, uint[] Items, ListingEntry[] Entries)[] groups, bool? includeSalesTax, Action<bool>? finished, CancellationToken token)
    {
      var firstRequest = true;
      var queries = 0;
      var priced = 0;
      var allPriced = false;
      var elapsed = Stopwatch.StartNew();

      try
      {
        foreach (var group in groups)
        {
          foreach (var itemId in group.Items)
          {
            token.ThrowIfCancellationRequested();

            var forItem = group.Entries.Where(e => e.SourceItem.RowId == itemId).ToArray();
            var quality = QualityAsked(forItem);
            var cooldowns = firstRequest ? group.Targets.Length - 1 : group.Targets.Length;
            var startedUtc = DateTime.UtcNow;
            var onSale = new List<ResolvedListing>();
            var failures = new List<string>();

            foreach (var target in group.Targets)
            {
              if (!firstRequest)
              {
                await Task.Delay(RequestDelayMilliseconds, token).ConfigureAwait(false);
              }

              firstRequest = false;
              queries++;

              var (listings, error) = await this.FetchListings(itemId, target, quality, includeSalesTax, token).ConfigureAwait(false);

              if (error.Length > 0)
              {
                failures.Add($"{target}: {error}");
              }
              else
              {
                onSale.AddRange(listings);
              }
            }

            token.ThrowIfCancellationRequested();

            // Part of a scope is not the scope: resolving against what did answer could pick a dearer
            // listing than one sitting on the target that did not, so the whole pair counts as failed.
            var failure = string.Join("; ", failures);

            if (failure.Length == 0)
            {
              priced++;
            }

            // How long this pair's requests really took, so its answer is revealed over the time the
            // next one needs.
            var requestGuess = Math.Max(200d, (DateTime.UtcNow - startedUtc).TotalMilliseconds - (cooldowns * RequestDelayMilliseconds));
            var window = (group.Targets.Length * RequestDelayMilliseconds) + requestGuess;

            // The buy list is read while the window draws, so it may only be touched on the framework thread.
            await this.plugin.Framework
              .RunOnFrameworkThread(() => this.Apply(forItem, onSale, failure, window))
              .ConfigureAwait(false);
          }
        }

        elapsed.Stop();
        allPriced = true;

        // A cancelled job keeps the previous stats, since it only priced part of what it was given.
        var stats = new QueryStats
        {
          Items = priced,
          Queries = queries,
          Scope = string.Join(" and ", groups.SelectMany(g => g.Targets).Distinct(StringComparer.OrdinalIgnoreCase)),
          Milliseconds = elapsed.ElapsedMilliseconds,
        };

        await this.plugin.Framework.RunOnFrameworkThread(() => this.RecordStats(stats)).ConfigureAwait(false);
      }
      catch (OperationCanceledException) when (token.IsCancellationRequested)
      {
        this.plugin.Log.Debug($"Cancelled pricing {this.CategoryName}.");
      }
      catch (Exception ex)
      {
        this.plugin.Log.Error(ex, $"Pricing {this.CategoryName} stopped on an unexpected error.");

        // Whatever the job had not reached yet would otherwise read "Refreshing" for good.
        var left = groups.SelectMany(g => g.Entries).ToArray();
        var reason = $"pricing stopped on an unexpected error: {ex.Message}";

        try
        {
          await this.plugin.Framework
            .RunOnFrameworkThread(() => this.Abandon(left, reason))
            .ConfigureAwait(false);
        }
        catch (Exception abandonError)
        {
          this.plugin.Log.Error(abandonError, $"Could not mark what {this.CategoryName} left unpriced.");
        }
      }

      if (finished != null)
      {
        await this.plugin.Framework.RunOnFrameworkThread(() => finished(allPriced)).ConfigureAwait(false);
      }
    }

    private void RecordStats(QueryStats stats)
    {
      this.plugin.Config.ShoppingListLastQuery = stats;
      this.plugin.PluginInterface.SavePluginConfig(this.plugin.Config);
    }

    /// <summary>
    /// Fetches every listing of one item on one target.
    /// </summary>
    /// <param name="itemId">The row id of the item to fetch.</param>
    /// <param name="target">The world, data centre or region to fetch from.</param>
    /// <param name="hq">True for high quality listings only, false for normal quality only, null for both.</param>
    /// <param name="includeSalesTax">Whether the prices have the gil sales tax folded in, or null to go by the settings.</param>
    /// <param name="token">Cancels the fetch.</param>
    /// <returns>The listings and an empty error, or no listings and why the request failed.</returns>
    /// <remarks>
    /// A request that never landed is a failure of its own, not an empty market: read as "nothing on
    /// sale" it would drop the entry's listings and mark a direct entry's listing as sold, which is
    /// exactly what the user cannot tell apart from a real answer.
    /// </remarks>
    private async Task<(IReadOnlyList<ResolvedListing> Listings, string Error)> FetchListings(uint itemId, string target, bool? hq, bool? includeSalesTax, CancellationToken token)
    {
      try
      {
        var data = await this.plugin.UniversalisClient
          .GetMarketData(itemId, target, ListingsPerRequest, 0, token, hq)
          .ConfigureAwait(false);

        var withTax = includeSalesTax ?? !this.plugin.Config.NoGilSalesTax;

        var listings = data.Listings
          .Select(listing => ResolvedListing.FromListing(listing, withTax, data.WorldName ?? target))
          .ToArray();

        return (listings, string.Empty);
      }
      catch (OperationCanceledException ex) when (!token.IsCancellationRequested)
      {
        // HttpClient gives up on a request that takes too long by cancelling it, which is not the job
        // being cancelled and must not end it.
        this.plugin.Log.Warning(ex, $"Timed out on item {itemId} on {target} while pricing {this.CategoryName}.");
        return (Array.Empty<ResolvedListing>(), UniversalisFailure.TimedOut);
      }
      catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
      {
        // One bad request should not abandon the rest of the job, so only this pair is given up on.
        this.plugin.Log.Warning(ex, $"Could not price item {itemId} on {target} while pricing {this.CategoryName}.");
        return (Array.Empty<ResolvedListing>(), UniversalisFailure.Describe(ex));
      }
    }

    /// <summary>
    /// Resolves every entry buying one item in one market against what that market handed back.
    /// </summary>
    /// <param name="entries">The entries the answer is for.</param>
    /// <param name="onSale">Every listing of their item across their market, which can be none.</param>
    /// <param name="failure">Why part of the market did not answer, or an empty string when all of it did.</param>
    /// <param name="windowMilliseconds">How long the next answer is expected to take.</param>
    private void Apply(ListingEntry[] entries, IReadOnlyList<ResolvedListing> onSale, string failure, double windowMilliseconds)
    {
      // Only the resolver decides what an entry buys, so a direct entry stays on its own listing even
      // though it is priced off the same array as everything else.
      foreach (var entry in entries)
      {
        if (failure.Length > 0)
        {
          entry.MarkRefreshFailed(failure);
        }
        else
        {
          this.plugin.ShoppingList.ApplyMatches(entry, ListingResolver.Resolve(entry, onSale));
        }
      }

      // Every entry here is the same item, so the pair is one line however many entries share it.
      if (failure.Length > 0 && entries.Length > 0)
      {
        this.AddProblem(entries[0], failure);
      }

      // One step per market and item pair, so the count reaches the total however many entries share one.
      this.pendingReveal.Enqueue(entries.Length > 0 ? entries[0] : null);

      this.revealPerMillisecond = this.pendingReveal.Count / Math.Max(windowMilliseconds, 1d);
      this.lastRevealUtc = DateTime.UtcNow;
    }

    /// <summary>
    /// Marks every entry a job had not got to yet as not priced, after the job stopped on an error.
    /// </summary>
    /// <param name="entries">Every entry the job was given.</param>
    /// <param name="reason">Why it stopped.</param>
    private void Abandon(IEnumerable<ListingEntry> entries, string reason)
    {
      var left = entries.Where(e => e.Refreshing).ToArray();

      foreach (var entry in left)
      {
        entry.MarkRefreshFailed(reason);
      }

      foreach (var entry in left.DistinctBy(e => e.SourceItem.RowId))
      {
        this.AddProblem(entry, reason);
      }
    }

    /// <summary>
    /// Writes down that an item could not be priced, for the window to show.
    /// </summary>
    /// <param name="entry">One of the item's entries.</param>
    /// <param name="reason">Why it could not be priced.</param>
    private void AddProblem(ListingEntry entry, string reason)
    {
      this.problems.Add($"{entry.SourceItem.Name.ExtractText()}: {reason}");
    }

    private void HandleFrameworkUpdateEvent(IFramework framework)
    {
      if (this.pendingReveal.Count == 0)
      {
        return;
      }

      var now = DateTime.UtcNow;
      var due = (int)((now - this.lastRevealUtc).TotalMilliseconds * this.revealPerMillisecond);

      if (due <= 0)
      {
        return;
      }

      for (var i = 0; i < due && this.pendingReveal.Count > 0; i++)
      {
        var entry = this.pendingReveal.Dequeue();

        if (entry != null)
        {
          entry.Refreshing = false;
        }

        this.Counted++;
      }

      this.lastRevealUtc = now;
    }
  }
}
