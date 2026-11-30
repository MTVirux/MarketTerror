// <copyright file="IpcProvider.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Ipc
{
  using System;
  using System.Collections.Generic;
  using System.Diagnostics.CodeAnalysis;
  using System.Linq;
  using System.Text.Json;
  using System.Text.Json.Serialization;
  using Dalamud.Plugin.Ipc;
  using Lumina.Excel.Sheets;
  using MarketTerror.Models;
  using MarketTerror.Models.ShoppingList;

  /// <summary>
  /// The IPC other plugins use to make Market Terror buy off the Market Board.
  /// </summary>
  /// <remarks>
  /// Every call is answered on the framework thread and never throws back at the caller: a call that
  /// cannot be served is answered with the reason instead, and a rejected call leaves no record.
  /// Buying needs both <see cref="MarketTerrorConfig.ShoppingListBuyEnabled"/> and
  /// <see cref="MarketTerrorConfig.IpcBuyEnabled"/>. Every price is what the character really pays,
  /// gil sales tax included.
  /// </remarks>
  internal sealed class IpcProvider : IDisposable
  {
    private const int ApiVersion = 1;

    private const long MaxGil = 999_999_999;

    private const int MaxQuantity = 9999;

    /// <summary>
    /// How many items or listings one request may carry.
    /// </summary>
    private const int MaxPerRequest = 100;

    private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
    {
      PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
      PropertyNameCaseInsensitive = true,
      Converters = { new JsonStringEnumConverter() },
    };

    private readonly MarketTerrorPlugin plugin;

    private readonly MarketReach reach;

    private readonly IpcBuyQueue queue;

    /// <summary>
    /// Every func the provider registered, so each can be unregistered again.
    /// </summary>
    private readonly List<ICallGateProvider> funcs = new List<ICallGateProvider>();

    private readonly ICallGateProvider<int, uint, bool, int, string, long, object> listingBought;

    private readonly ICallGateProvider<int, uint, string, string, object> listingFailed;

    private readonly ICallGateProvider<int, string, object> requestFinished;

    private bool isDisposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="IpcProvider"/> class.
    /// </summary>
    /// <param name="plugin">The plugin instance.</param>
    public IpcProvider(MarketTerrorPlugin plugin)
    {
      this.plugin = plugin ?? throw new ArgumentNullException(nameof(plugin));
      this.reach = new MarketReach(plugin);
      this.queue = new IpcBuyQueue(plugin, this.reach);

      var ipc = plugin.PluginInterface;

      this.listingBought = ipc.GetIpcProvider<int, uint, bool, int, string, long, object>("MarketTerror.ListingBought");
      this.listingFailed = ipc.GetIpcProvider<int, uint, string, string, object>("MarketTerror.ListingFailed");
      this.requestFinished = ipc.GetIpcProvider<int, string, object>("MarketTerror.RequestFinished");

      this.queue.ListingFinished += this.OnListingFinished;
      this.queue.RequestFinished += this.OnRequestFinished;

      this.Keep(ipc.GetIpcProvider<int>("MarketTerror.ApiVersion"))
        .RegisterFunc(() => ApiVersion);

      this.Keep(ipc.GetIpcProvider<bool>("MarketTerror.IsEnabled"))
        .RegisterFunc(() => this.Answer("IsEnabled", () => this.queue.IsEnabled, _ => false));

      this.Keep(ipc.GetIpcProvider<string, string>("MarketTerror.CanReach"))
        .RegisterFunc(scope => this.Answer("CanReach", () => this.CanReach(scope), error => error));

      this.Keep(ipc.GetIpcProvider<uint, string, bool, int, long, (int RequestId, string Error)>("MarketTerror.BuyListing"))
        .RegisterFunc((itemId, world, hq, quantity, maxUnitPrice) =>
          this.Answer("BuyListing", () => this.BuyListing(itemId, world, hq, quantity, maxUnitPrice), Rejected));

      this.Keep(ipc.GetIpcProvider<string, long, (int RequestId, string Error)>("MarketTerror.BuyListings"))
        .RegisterFunc((listingsJson, maxTotalSpend) =>
          this.Answer("BuyListings", () => this.BuyListings(listingsJson, maxTotalSpend), Rejected));

      this.Keep(ipc.GetIpcProvider<uint[], string, int, long, long, (int RequestId, string Error)>("MarketTerror.BuyItems"))
        .RegisterFunc((itemIds, scope, quality, maxUnitPrice, maxTotalSpend) =>
          this.Answer("BuyItems", () => this.BuyItems(itemIds, scope, quality, maxUnitPrice, maxTotalSpend), Rejected));

      this.Keep(ipc.GetIpcProvider<int, bool>("MarketTerror.Cancel"))
        .RegisterFunc(requestId => this.Answer("Cancel", () => this.queue.Cancel(requestId), _ => false));

      this.Keep(ipc.GetIpcProvider<bool>("MarketTerror.IsRunning"))
        .RegisterFunc(() => this.Answer("IsRunning", () => this.queue.IsBusy, _ => false));

      this.Keep(ipc.GetIpcProvider<string>("MarketTerror.GetStatus"))
        .RegisterFunc(() => this.Answer("GetStatus", () => this.Status(), _ => string.Empty));

      this.Keep(ipc.GetIpcProvider<int, string>("MarketTerror.GetResult"))
        .RegisterFunc(requestId => this.Answer("GetResult", () => this.Result(requestId), _ => string.Empty));
    }

    /// <inheritdoc/>
    public void Dispose()
    {
      if (this.isDisposed)
      {
        return;
      }

      foreach (var func in this.funcs)
      {
        func.UnregisterFunc();
      }

      this.funcs.Clear();

      // The queue ends every request it still holds as it goes, which subscribers still have to hear about.
      this.queue.Dispose();
      this.queue.ListingFinished -= this.OnListingFinished;
      this.queue.RequestFinished -= this.OnRequestFinished;
      this.isDisposed = true;
    }

    private static (int RequestId, string Error) Rejected(string reason)
    {
      return (0, reason);
    }

    private static string CheckGil(string name, long gil)
    {
      return gil is < 1 or > MaxGil
        ? FormattableString.Invariant($"{name} has to be between 1 and {MaxGil:N0} gil, not {gil:N0}.")
        : string.Empty;
    }

    private static string UnknownScope(string? scope)
    {
      return string.IsNullOrWhiteSpace(scope)
        ? "No scope was given."
        : $"\"{scope}\" is not a world, data centre or region.";
    }

    /// <summary>
    /// Holds on to a func provider so it is unregistered with the rest.
    /// </summary>
    /// <typeparam name="T">The provider type.</typeparam>
    /// <param name="provider">The provider.</param>
    /// <returns>The same provider.</returns>
    private T Keep<T>(T provider)
      where T : ICallGateProvider
    {
      this.funcs.Add(provider);
      return provider;
    }

    /// <summary>
    /// Runs an IPC handler on the framework thread and turns anything it throws into an answer.
    /// </summary>
    /// <typeparam name="T">What the call returns.</typeparam>
    /// <param name="endpoint">The name of the call, for the log.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="failed">Builds the answer from the error when the handler throws.</param>
    /// <returns>The handler's answer.</returns>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Another plugin's call must be answered, never thrown back at it")]
    private T Answer<T>(string endpoint, Func<T> handler, Func<string, T> failed)
    {
      try
      {
        var framework = this.plugin.Framework;

        return framework.IsInFrameworkUpdateThread
          ? handler()
          : framework.RunOnFrameworkThread(handler).GetAwaiter().GetResult();
      }
      catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
      {
        this.plugin.Log.Error(ex, $"The IPC call MarketTerror.{endpoint} failed.");
        return failed("internal error: " + ex.Message);
      }
    }

    private string CanReach(string? scope)
    {
      var target = this.reach.Find(scope);

      return target == null ? UnknownScope(scope) : this.reach.CanReach(target);
    }

    private (int RequestId, string Error) BuyListing(uint itemId, string? world, bool hq, int quantity, long maxUnitPrice)
    {
      var unavailable = this.queue.WhyUnavailable();

      if (unavailable.Length > 0)
      {
        return Rejected(unavailable);
      }

      var invalid = this.MakeListing(itemId, world, hq, quantity, maxUnitPrice, out var entry);

      if (entry == null)
      {
        return Rejected(invalid);
      }

      var unreachable = this.reach.CanReach(entry.Scope);

      if (unreachable.Length > 0)
      {
        return Rejected(unreachable);
      }

      return this.Enqueue(new IpcBuyRequest(IpcRequestKind.Listing, new[] { entry })
      {
        MaxUnitPrice = maxUnitPrice,
        MaxTotalSpend = maxUnitPrice * quantity,
      });
    }

    private (int RequestId, string Error) BuyListings(string? listingsJson, long maxTotalSpend)
    {
      var unavailable = this.queue.WhyUnavailable();

      if (unavailable.Length > 0)
      {
        return Rejected(unavailable);
      }

      var invalidSpend = CheckGil("maxTotalSpend", maxTotalSpend);

      if (invalidSpend.Length > 0)
      {
        return Rejected(invalidSpend);
      }

      IpcListingInput?[]? inputs;

      try
      {
        inputs = JsonSerializer.Deserialize<IpcListingInput?[]>(listingsJson ?? string.Empty, JsonOptions);
      }
      catch (JsonException ex)
      {
        return Rejected($"listingsJson is not a valid JSON array of listings: {ex.Message}");
      }

      if (inputs == null || inputs.Length is < 1 or > MaxPerRequest)
      {
        return Rejected(FormattableString.Invariant($"listingsJson has to hold between 1 and {MaxPerRequest} listings, not {inputs?.Length ?? 0}."));
      }

      var entries = new List<ListingEntry>();

      for (var i = 0; i < inputs.Length; i++)
      {
        var input = inputs[i];

        if (input == null)
        {
          return Rejected(FormattableString.Invariant($"Listing {i + 1} is empty."));
        }

        var invalid = this.MakeListing(input.ItemId, input.World, input.Hq, input.Quantity, input.MaxUnitPrice, out var entry);

        if (entry == null)
        {
          return Rejected(FormattableString.Invariant($"Listing {i + 1}: {invalid}"));
        }

        entries.Add(entry);
      }

      // Unreachable listings only fail on their own when the batch runs, unless none of them can be reached.
      var unreachable = entries.Select(e => this.reach.CanReach(e.Scope)).ToArray();

      if (unreachable.All(why => why.Length > 0))
      {
        return Rejected(string.Join(" ", unreachable.Distinct(StringComparer.Ordinal)));
      }

      return this.Enqueue(new IpcBuyRequest(IpcRequestKind.Listings, entries)
      {
        MaxTotalSpend = maxTotalSpend,
      });
    }

    private (int RequestId, string Error) BuyItems(uint[]? itemIds, string? scope, int quality, long maxUnitPrice, long maxTotalSpend)
    {
      var unavailable = this.queue.WhyUnavailable();

      if (unavailable.Length > 0)
      {
        return Rejected(unavailable);
      }

      var ids = (itemIds ?? Array.Empty<uint>()).Distinct().ToArray();

      if (ids.Length is < 1 or > MaxPerRequest)
      {
        return Rejected(FormattableString.Invariant($"itemIds has to hold between 1 and {MaxPerRequest} different items, not {ids.Length}."));
      }

      var items = new List<Item>();

      foreach (var id in ids)
      {
        var invalidItem = this.CheckItem(id, out var item);

        if (invalidItem.Length > 0)
        {
          return Rejected(invalidItem);
        }

        items.Add(item);
      }

      if (quality is < 0 or > 2)
      {
        return Rejected(FormattableString.Invariant($"quality has to be 0 (any), 1 (HQ only) or 2 (NQ only), not {quality}."));
      }

      var invalidGil = CheckGil("maxUnitPrice", maxUnitPrice);

      if (invalidGil.Length == 0)
      {
        invalidGil = CheckGil("maxTotalSpend", maxTotalSpend);
      }

      if (invalidGil.Length > 0)
      {
        return Rejected(invalidGil);
      }

      var target = this.reach.Find(scope);

      if (target == null)
      {
        return Rejected(UnknownScope(scope));
      }

      var unreachable = this.reach.CanReach(target);

      if (unreachable.Length > 0)
      {
        return Rejected(unreachable);
      }

      var entries = items
        .Select(item => new ListingEntry(item, target, ListingKind.Conditional)
        {
          Conditions = new ListingConditions
          {
            MaxUnitPrice = maxUnitPrice,
            Quality = (QualityFilter)quality,
            MaxSpend = maxTotalSpend,
          },
        })
        .ToArray();

      return this.Enqueue(new IpcBuyRequest(IpcRequestKind.Items, entries)
      {
        ScopeName = this.reach.Name(target),
        MaxUnitPrice = maxUnitPrice,
        MaxTotalSpend = maxTotalSpend,
      });
    }

    private (int RequestId, string Error) Enqueue(IpcBuyRequest request)
    {
      if (this.queue.IsFull)
      {
        return Rejected(FormattableString.Invariant($"Market Terror already has {IpcBuyQueue.MaxQueued} requests waiting; try again once one has finished."));
      }

      return (this.queue.Enqueue(request), string.Empty);
    }

    /// <summary>
    /// Checks one listing's shape and makes the entry that buys it.
    /// </summary>
    /// <param name="itemId">The row id of the item.</param>
    /// <param name="world">The world the listing is on.</param>
    /// <param name="hq">Whether the listing is high quality.</param>
    /// <param name="quantity">The exact stack size.</param>
    /// <param name="maxUnitPrice">The most a unit may cost, tax included.</param>
    /// <param name="entry">The entry, or null when the listing is not valid.</param>
    /// <returns>Why the listing is not valid, or an empty string.</returns>
    private string MakeListing(uint itemId, string? world, bool hq, int quantity, long maxUnitPrice, out ListingEntry? entry)
    {
      entry = null;

      var invalidItem = this.CheckItem(itemId, out var item);

      if (invalidItem.Length > 0)
      {
        return invalidItem;
      }

      var found = this.reach.FindWorld(world);

      if (found == null)
      {
        return string.IsNullOrWhiteSpace(world) ? "No world was given." : $"\"{world}\" is not a public world.";
      }

      if (quantity is < 1 or > MaxQuantity)
      {
        return FormattableString.Invariant($"quantity has to be between 1 and {MaxQuantity}, not {quantity}.");
      }

      var invalidPrice = CheckGil("maxUnitPrice", maxUnitPrice);

      if (invalidPrice.Length > 0)
      {
        return invalidPrice;
      }

      var listing = new ResolvedListing(maxUnitPrice, quantity, hq, found.Name, string.Empty, string.Empty);

      entry = new ListingEntry(item, new ListingScope(found.Name, MarketScope.World), ListingKind.Direct) { Target = listing };
      entry.SetMatches(new[] { listing });
      return string.Empty;
    }

    /// <summary>
    /// Checks that an item exists and can be sold on the Market Board.
    /// </summary>
    /// <param name="itemId">The row id of the item.</param>
    /// <param name="item">The item's row, or the default row when it does not exist.</param>
    /// <returns>Why the item cannot be bought, or an empty string.</returns>
    private string CheckItem(uint itemId, out Item item)
    {
      var row = this.plugin.DataManager.GetExcelSheet<Item>().GetRowOrDefault(itemId);

      item = row.GetValueOrDefault();

      if (!row.HasValue)
      {
        return FormattableString.Invariant($"Item {itemId} does not exist.");
      }

      return item.ItemSearchCategory.RowId > 0
        ? string.Empty
        : FormattableString.Invariant($"Item {itemId} cannot be sold on the Market Board.");
    }

    private string Status()
    {
      var status = new IpcStatusReport
      {
        Enabled = this.queue.IsEnabled,
        Running = this.queue.IsBusy,
        Queued = this.queue.QueuedCount,
        Request = this.queue.Current?.Report(this.plugin.ShoppingListBuyer),
      };

      return JsonSerializer.Serialize(status, JsonOptions);
    }

    private string Result(int requestId)
    {
      var request = this.queue.Find(requestId);

      return request == null
        ? string.Empty
        : JsonSerializer.Serialize(request.Report(this.plugin.ShoppingListBuyer), JsonOptions);
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A subscriber that throws must not break the buy run")]
    private void OnListingFinished(IpcBuyRequest request, IpcListingReport listing)
    {
      try
      {
        if (listing.State == IpcListingState.Bought)
        {
          this.listingBought.SendMessage(request.Id, listing.ItemId, listing.Hq, (int)listing.Quantity, listing.World, listing.TotalPaid);
        }
        else
        {
          this.listingFailed.SendMessage(request.Id, listing.ItemId, listing.World, listing.Reason);
        }
      }
      catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
      {
        this.plugin.Log.Warning(ex, $"A subscriber threw on a listing of IPC request {request.Id}.");
      }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A subscriber that throws must not break the buy run")]
    private void OnRequestFinished(IpcBuyRequest request)
    {
      try
      {
        this.requestFinished.SendMessage(request.Id, request.State.ToString());
      }
      catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
      {
        this.plugin.Log.Warning(ex, $"A subscriber threw on the end of IPC request {request.Id}.");
      }
    }
  }
}
