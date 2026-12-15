// <copyright file="IpcBuyQueue.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Ipc
{
  using System;
  using System.Collections.Generic;
  using System.Diagnostics.CodeAnalysis;
  using System.Linq;
  using Dalamud.Plugin.Services;
  using MarketTerror.Models.ShoppingList;
  using MarketTerror.Services;

  /// <summary>
  /// Runs the buy requests other plugins send, one at a time, through the same price scan and buyer the
  /// shopping list uses.
  /// </summary>
  /// <remarks>
  /// Only ever touched on the framework thread. A request waits until neither the buyer nor the price
  /// scan is busy, so it never cuts into something the player started, and the next one is only
  /// started from the framework update.
  /// </remarks>
  internal sealed class IpcBuyQueue : IDisposable
  {
    /// <summary>
    /// How many requests may wait for their turn at once.
    /// </summary>
    public const int MaxQueued = 20;

    /// <summary>
    /// How many finished requests are kept for <c>MarketTerror.GetResult</c>.
    /// </summary>
    private const int KeptResults = 100;

    private const string CancelledThroughIpc = "cancelled through the IPC";

    private const string Unloaded = "Market Terror was unloaded";

    private const string StoppedBeforeTried = "the run stopped before this listing was tried";

    private readonly MarketTerrorPlugin plugin;

    private readonly MarketReach reach;

    private readonly List<IpcBuyRequest> queued = new List<IpcBuyRequest>();

    private readonly Queue<IpcBuyRequest> finished = new Queue<IpcBuyRequest>();

    private IpcBuyRequest? current;

    private int nextId = 1;

    private bool isDisposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="IpcBuyQueue"/> class.
    /// </summary>
    /// <param name="plugin">The plugin instance.</param>
    /// <param name="reach">Says which markets the logged in character can buy in.</param>
    public IpcBuyQueue(MarketTerrorPlugin plugin, MarketReach reach)
    {
      this.plugin = plugin ?? throw new ArgumentNullException(nameof(plugin));
      this.reach = reach ?? throw new ArgumentNullException(nameof(reach));

      this.plugin.Framework.Update += this.OnFrameworkUpdate;
      this.Buyer.ListingFinished += this.OnListingFinished;
      this.Buyer.RunFinished += this.OnRunFinished;
    }

    /// <summary>
    /// Raised once for every listing of a request that was bought or failed.
    /// </summary>
    public event Action<IpcBuyRequest, IpcListingReport>? ListingFinished;

    /// <summary>
    /// Raised once for every request that got an id, when it ends.
    /// </summary>
    public event Action<IpcBuyRequest>? RequestFinished;

    /// <summary>
    /// Gets a value indicating whether other plugins may buy through the IPC.
    /// </summary>
    public bool IsEnabled => this.plugin.Config.ShoppingListBuyEnabled && this.plugin.Config.IpcBuyEnabled;

    /// <summary>
    /// Gets a value indicating whether a request is queued or running.
    /// </summary>
    public bool IsBusy => this.current != null || this.queued.Count > 0;

    /// <summary>
    /// Gets a value indicating whether no more requests may be queued.
    /// </summary>
    public bool IsFull => this.queued.Count >= MaxQueued;

    /// <summary>
    /// Gets how many requests are waiting for their turn.
    /// </summary>
    public int QueuedCount => this.queued.Count;

    /// <summary>
    /// Gets the request that is running, or null.
    /// </summary>
    public IpcBuyRequest? Current => this.current;

    private ShoppingListBuyer Buyer => this.plugin.ShoppingListBuyer;

    private ShoppingListBulkAdd Scan => this.plugin.ShoppingListBulkAdd;

    /// <summary>
    /// Says why nothing can be bought through the IPC right now.
    /// </summary>
    /// <returns>The reason, or an empty string when buying is open.</returns>
    public string WhyUnavailable()
    {
      if (!this.plugin.Config.ShoppingListBuyEnabled)
      {
        return "Buying from the shopping list is switched off in Market Terror's settings.";
      }

      if (!this.plugin.Config.IpcBuyEnabled)
      {
        return "Letting other plugins buy is switched off in Market Terror's settings.";
      }

      return this.plugin.ClientState.IsLoggedIn ? string.Empty : "No character is logged in.";
    }

    /// <summary>
    /// Puts a request at the back of the queue.
    /// </summary>
    /// <param name="request">The request, already checked.</param>
    /// <returns>The id the request was given.</returns>
    public int Enqueue(IpcBuyRequest request)
    {
      ArgumentNullException.ThrowIfNull(request);

      request.Id = this.nextId++;
      this.queued.Add(request);
      return request.Id;
    }

    /// <summary>
    /// Looks a request up by id, whether it is queued, running or finished.
    /// </summary>
    /// <param name="requestId">The id.</param>
    /// <returns>The request, or null when the id is unknown or has been forgotten.</returns>
    public IpcBuyRequest? Find(int requestId)
    {
      if (this.current?.Id == requestId)
      {
        return this.current;
      }

      return this.queued.Find(r => r.Id == requestId) ?? this.finished.FirstOrDefault(r => r.Id == requestId);
    }

    /// <summary>
    /// Cancels a request, or every request.
    /// </summary>
    /// <param name="requestId">The id of the request, or 0 for every request.</param>
    /// <returns>True when something was cancelled.</returns>
    /// <remarks>
    /// A queued request ends at once. A running one stops as soon as it can: a scan when it notices, a
    /// buy run after the listing in flight.
    /// </remarks>
    public bool Cancel(int requestId)
    {
      var cancelled = false;

      foreach (var request in this.queued.Where(r => requestId == 0 || r.Id == requestId).ToArray())
      {
        // A listener told about an earlier one may already have cancelled this one.
        if (this.queued.Remove(request))
        {
          this.Finish(request, IpcRequestState.Cancelled, CancelledThroughIpc);
          cancelled = true;
        }
      }

      var running = this.current;

      if (running == null || (requestId != 0 && running.Id != requestId))
      {
        return cancelled;
      }

      running.CancelRequested = true;
      this.Halt(running);
      return true;
    }

    /// <inheritdoc/>
    /// <remarks>Every request still waiting or running ends as cancelled, so whoever is waiting on it hears so.</remarks>
    public void Dispose()
    {
      if (this.isDisposed)
      {
        return;
      }

      this.isDisposed = true;
      this.plugin.Framework.Update -= this.OnFrameworkUpdate;
      this.Buyer.ListingFinished -= this.OnListingFinished;
      this.Buyer.RunFinished -= this.OnRunFinished;

      foreach (var request in this.queued.ToArray())
      {
        this.Finish(request, IpcRequestState.Cancelled, Unloaded);
      }

      this.queued.Clear();

      if (this.current != null)
      {
        this.Finish(this.current, IpcRequestState.Cancelled, Unloaded);
      }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Must never throw into the framework update loop")]
    private void OnFrameworkUpdate(IFramework framework)
    {
      try
      {
        var running = this.current;

        if (running == null)
        {
          this.StartNext();
        }
        else if (running.StopError.Length == 0 && this.CharacterChanged(running))
        {
          running.StopError = "the logged in character changed while the request was running";
          this.Halt(running);
        }
        else if (running is { State: IpcRequestState.Scanning, Priced: true } && this.IsIdle())
        {
          this.StartBuying(running);
        }
      }
      catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
      {
        this.plugin.Log.Error(ex, "An IPC buy request stopped on an unexpected error.");

        if (this.current != null)
        {
          this.Finish(this.current, IpcRequestState.Failed, "internal error: " + ex.Message);
        }
      }
    }

    private bool IsIdle()
    {
      return !this.Buyer.IsRunning && !this.Scan.IsRunning;
    }

    /// <summary>
    /// Checks whether a different character is logged in than the one a request started on.
    /// </summary>
    /// <param name="request">The running request.</param>
    /// <returns>True when another character is logged in.</returns>
    /// <remarks>Travelling to another data centre logs the same character out and back in, which does not count.</remarks>
    private bool CharacterChanged(IpcBuyRequest request)
    {
      var state = this.plugin.PlayerState;

      return this.plugin.ClientState.IsLoggedIn && state.IsLoaded && state.ContentId != 0 && state.ContentId != request.ContentId;
    }

    /// <summary>
    /// Says why a request cannot go on buying for the character that is logged in now.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The reason, or an empty string when it can go on.</returns>
    private string WhyBlocked(IpcBuyRequest request)
    {
      var blocked = this.WhyUnavailable();

      if (blocked.Length == 0 && request.Kind == IpcRequestKind.Items)
      {
        blocked = this.reach.CanReach(request.Entries[0].Scope);
      }

      return blocked;
    }

    /// <summary>
    /// Stops a running request as soon as it can, after which it ends through <see cref="FinishStopped"/>.
    /// </summary>
    /// <param name="request">The running request.</param>
    private void Halt(IpcBuyRequest request)
    {
      if (request.State == IpcRequestState.Scanning && request.Priced)
      {
        this.FinishStopped(request);
      }
      else if (request.State == IpcRequestState.Scanning)
      {
        this.Scan.Cancel();
      }
      else if (request.State == IpcRequestState.Buying)
      {
        this.Buyer.Cancel();
      }
    }

    /// <summary>
    /// Ends a request that was stopped on purpose: failed when it had to stop, cancelled when it was asked to.
    /// </summary>
    /// <param name="request">The request.</param>
    private void FinishStopped(IpcBuyRequest request)
    {
      if (request.StopError.Length > 0)
      {
        this.Finish(request, IpcRequestState.Failed, request.StopError);
      }
      else
      {
        this.Finish(request, IpcRequestState.Cancelled, CancelledThroughIpc);
      }
    }

    /// <summary>
    /// Starts the request at the front of the queue, once nothing else is buying or pricing.
    /// </summary>
    private void StartNext()
    {
      if (this.queued.Count == 0 || !this.IsIdle())
      {
        return;
      }

      var request = this.queued[0];
      this.queued.RemoveAt(0);
      this.current = request;

      // The character may have changed, or the settings been switched off, while the request waited.
      var blocked = this.WhyBlocked(request);

      if (blocked.Length > 0)
      {
        this.Finish(request, IpcRequestState.Failed, blocked);
        return;
      }

      request.ContentId = this.plugin.PlayerState.ContentId;
      this.plugin.ChatGui.Print(request.Announcement());

      if (request.Kind == IpcRequestKind.Items)
      {
        this.StartScan(request);
      }
      else
      {
        this.StartBuying(request);
      }
    }

    /// <summary>
    /// Prices an items request's entries against Universalis, tax included.
    /// </summary>
    /// <param name="request">The request.</param>
    private void StartScan(IpcBuyRequest request)
    {
      request.State = IpcRequestState.Scanning;

      var started = this.Scan.StartRefresh(
        request.Entries,
        $"IPC request {request.Id}",
        includeSalesTax: true,
        finished: priced => this.OnScanFinished(request, priced));

      if (!started)
      {
        this.Finish(request, IpcRequestState.Failed, "the price scan could not start");
      }
    }

    private void OnScanFinished(IpcBuyRequest request, bool priced)
    {
      if (this.isDisposed || !ReferenceEquals(this.current, request) || request.State != IpcRequestState.Scanning)
      {
        return;
      }

      if (request.CancelRequested || request.StopError.Length > 0)
      {
        this.FinishStopped(request);
      }
      else if (!priced)
      {
        this.Finish(request, IpcRequestState.Cancelled, "the price scan was stopped before it finished");
      }
      else
      {
        request.Priced = true;
      }
    }

    /// <summary>
    /// Hands whatever of a request can be bought to the buyer.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <remarks>
    /// The buyer can report listings, and even end the run, before it returns, so the request is put in
    /// its buying state with every listing it reports on set up first.
    /// </remarks>
    private void StartBuying(IpcBuyRequest request)
    {
      // The scan can take minutes, long enough for the settings or the character to change.
      var blocked = request.Kind == IpcRequestKind.Items ? this.WhyBlocked(request) : string.Empty;

      if (blocked.Length > 0)
      {
        this.Finish(request, IpcRequestState.Failed, blocked);
        return;
      }

      var entries = request.Kind == IpcRequestKind.Items
        ? this.PricedEntries(request)
        : this.ReachableEntries(request);

      // A listener told about a listing that could not be reached may have cancelled the request.
      if (request.CancelRequested)
      {
        this.FinishStopped(request);
        return;
      }

      if (entries.Count == 0)
      {
        // An items request that found nothing to buy did what it was asked; a listing request did not.
        if (request.Kind == IpcRequestKind.Items)
        {
          this.Finish(request, IpcRequestState.Completed, string.Empty);
        }
        else
        {
          this.Finish(request, IpcRequestState.Failed, request.FailureSummary());
        }

        return;
      }

      request.State = IpcRequestState.Buying;

      if (!this.Buyer.BuyAll(entries, request.SpendCap, forceSalesTax: true))
      {
        this.Finish(request, IpcRequestState.Failed, "the buy run could not start");
      }
    }

    /// <summary>
    /// Picks the listings of a listing request the logged in character can still buy, and fails the rest.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The entries to buy.</returns>
    private List<ListingEntry> ReachableEntries(IpcBuyRequest request)
    {
      var entries = new List<ListingEntry>();

      foreach (var entry in request.Entries)
      {
        var why = this.reach.CanReach(entry.Scope);

        if (why.Length == 0 && !this.Buyer.CanBuy(entry, out var cannotBuy))
        {
          why = cannotBuy;
        }

        if (why.Length == 0)
        {
          entries.Add(entry);
          continue;
        }

        var report = request.Fail(entry.Matches[0], why);

        if (report != null)
        {
          this.ListingFinished?.Invoke(request, report);
        }
      }

      return entries;
    }

    /// <summary>
    /// Picks the entries of a priced items request that have something to buy, and skips the rest.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The entries to buy.</returns>
    private List<ListingEntry> PricedEntries(IpcBuyRequest request)
    {
      var entries = new List<ListingEntry>();

      foreach (var entry in request.Entries)
      {
        var live = entry.Live.ToArray();

        // A scan that could not reach Universalis found out nothing, which is not the same as nothing listed.
        if (entry.RefreshError.Length > 0)
        {
          request.Skip(entry, $"could not be priced: {entry.RefreshError}");
          continue;
        }

        if (live.Length == 0)
        {
          request.SkipUnlisted(entry);
          continue;
        }

        if (!this.Buyer.CanBuy(entry, out var why))
        {
          request.Skip(entry, why);
          continue;
        }

        foreach (var listing in live)
        {
          request.Track(entry, listing);
        }

        entries.Add(entry);
      }

      return entries;
    }

    private void OnListingFinished(ListingEntry entry, ResolvedListing listing, BuyResult result)
    {
      var request = this.current;

      if (request is not { State: IpcRequestState.Buying })
      {
        return;
      }

      var report = request.Record(listing, result);

      if (report != null)
      {
        this.ListingFinished?.Invoke(request, report);
      }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The buyer raises this while settling its run, which must not be left half done")]
    private void OnRunFinished(string reason)
    {
      var request = this.current;

      if (request is not { State: IpcRequestState.Buying })
      {
        return;
      }

      try
      {
        if (request.CancelRequested || request.StopError.Length > 0)
        {
          this.FinishStopped(request);
        }
        else if (reason.Length == 0)
        {
          this.Finish(request, IpcRequestState.Completed, string.Empty);
        }
        else if (string.Equals(reason, "cancelled", StringComparison.Ordinal))
        {
          this.Finish(request, IpcRequestState.Cancelled, "the buy run was cancelled");
        }
        else
        {
          this.Finish(request, IpcRequestState.Failed, reason);
        }
      }
      catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
      {
        this.plugin.Log.Error(ex, $"Could not finish IPC request {request.Id}.");
      }
    }

    /// <summary>
    /// Ends a request, keeps it for <c>MarketTerror.GetResult</c>, and says so.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="state">How it ended.</param>
    /// <param name="error">Why it stopped early or never ran, or an empty string.</param>
    private void Finish(IpcBuyRequest request, IpcRequestState state, string error)
    {
      request.State = state;
      request.Error = error;

      foreach (var report in request.FailPending(StoppedBeforeTried))
      {
        this.ListingFinished?.Invoke(request, report);
      }

      if (ReferenceEquals(this.current, request))
      {
        this.current = null;
      }

      this.finished.Enqueue(request);

      while (this.finished.Count > KeptResults)
      {
        this.finished.Dequeue();
      }

      this.RequestFinished?.Invoke(request);
    }
  }
}
