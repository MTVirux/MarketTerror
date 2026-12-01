// <copyright file="MarketDataView.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Services
{
  using System;
  using System.Collections.Generic;
  using System.Linq;
  using System.Threading;
  using System.Threading.Tasks;
  using Lumina.Excel.Sheets;
  using MarketTerror.Models.FFXIVMT;
  using MarketTerror.Models.Universalis;

  /// <summary>
  /// One board's market data: what it is showing now, and the fetch that is filling it.
  /// </summary>
  /// <remarks>Responses come from and go back to the shared cache, so two boards on the same
  /// item and world pay for one fetch between them.</remarks>
  public sealed class MarketDataView : IDisposable
  {
    private readonly MarketTerrorPlugin plugin;

    private readonly MarketDataCache cache;

    private readonly ApiStatus status;

    private Task? currentRefreshTask;

    private CancellationTokenSource? currentRefreshCancellationTokenSource;

    private bool isDisposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarketDataView"/> class.
    /// </summary>
    /// <param name="plugin">The plugin instance.</param>
    /// <param name="cache">The market data shared by every board.</param>
    /// <param name="status">The shared API status poller.</param>
    public MarketDataView(MarketTerrorPlugin plugin, MarketDataCache cache, ApiStatus status)
    {
      this.plugin = plugin ?? throw new ArgumentNullException(nameof(plugin));
      this.cache = cache ?? throw new ArgumentNullException(nameof(cache));
      this.status = status ?? throw new ArgumentNullException(nameof(status));
    }

    /// <summary>
    /// Gets the market data for the item currently being shown, or null while it is loading or unavailable.
    /// </summary>
    public MarketDataResponse? MarketData { get; private set; }

    /// <summary>
    /// Gets the gilflux ranking for the item currently being shown, or null when there is none.
    /// </summary>
    public GilfluxRankingItem? Gilflux { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the gilflux ranking is being fetched.
    /// </summary>
    public bool IsLoadingGilflux { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the Universalis API answered the last check,
    /// or null while the first check is still running.
    /// </summary>
    public bool? IsUniversalisUp => this.status.IsUniversalisUp;

    /// <summary>
    /// Gets a value indicating whether the FFXIVMT API answered the last check,
    /// or null while the first check is still running.
    /// </summary>
    public bool? IsFFXIVMTUp => this.status.IsFFXIVMTUp;

    /// <summary>
    /// Empties the shared market data cache.
    /// </summary>
    public void ClearCache()
    {
      this.cache.Clear();
    }

    /// <summary>
    /// Starts fetching market data and gilflux rankings for an item, cancelling any fetch already in flight.
    /// </summary>
    /// <param name="item">The item to fetch data for.</param>
    /// <param name="targets">The world, data centre or region names to query. The first one's data is merged with the rest's.</param>
    public void Refresh(Item item, IReadOnlyList<string> targets)
    {
      ArgumentNullException.ThrowIfNull(targets);

      var targetNames = targets.ToArray();
      var queryTarget = targetNames.Length > 0 ? targetNames[0] : string.Empty;

      this.MarketData = null;
      this.Gilflux = null;

      if (this.currentRefreshTask?.Status != TaskStatus.RanToCompletion)
      {
        this.plugin.Log.Debug("Cancelling previous refresh task.");
        this.currentRefreshCancellationTokenSource?.Cancel();
      }

      this.currentRefreshCancellationTokenSource?.Dispose();
      this.currentRefreshCancellationTokenSource = new CancellationTokenSource();

      var itemId = item.RowId;
      var cancellationTokenSource = this.currentRefreshCancellationTokenSource;

      this.currentRefreshTask = Task.Run(
        async () =>
        {
          var cached = this.cache.Get(itemId, targetNames);

          if (cached != null)
          {
            this.MarketData = cached;
            return;
          }

          try
          {
            this.MarketData = await this.plugin.UniversalisClient
              .GetMarketData(
                itemId,
                queryTarget,
                this.plugin.Config.ListingCount,
                this.plugin.Config.HistoryCount,
                cancellationTokenSource.Token)
              .ConfigureAwait(false);

            foreach (var target in targetNames.Skip(1))
            {
              await this.Merge(itemId, target, cancellationTokenSource.Token).ConfigureAwait(false);
            }
          }
          catch (AggregateException ae)
          {
            this.plugin.Log.Warning(ae, $"Failed to fetch market data for item {itemId} from Universalis.");

            foreach (var ex in ae.InnerExceptions)
            {
              this.plugin.Log.Warning(ex, "Inner exception");
            }

            this.MarketData = null;
          }

          if (this.MarketData != null)
          {
            this.cache.Put(itemId, targetNames, this.MarketData);
          }

          this.IsLoadingGilflux = true;

          try
          {
            this.Gilflux = await this.plugin.FFXIVMTClient
              .GetGilfluxForItem(itemId, queryTarget, cancellationTokenSource.Token)
              .ConfigureAwait(false);
          }
          catch (OperationCanceledException)
          {
            this.Gilflux = null;
          }
          catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
          {
            this.plugin.Log.Warning(ex, "Failed to fetch FFXIVMT gilflux data.");
            this.Gilflux = null;
          }
          finally
          {
            this.IsLoadingGilflux = false;
          }
        },
        cancellationTokenSource.Token);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
      if (this.isDisposed)
      {
        return;
      }

      this.currentRefreshCancellationTokenSource?.Cancel();
      this.currentRefreshCancellationTokenSource?.Dispose();
      this.isDisposed = true;
    }

    private async Task Merge(uint itemId, string target, CancellationToken cancellationToken)
    {
      var extra = await this.plugin.UniversalisClient
        .GetMarketData(
          itemId,
          target,
          this.plugin.Config.ListingCount,
          this.plugin.Config.HistoryCount,
          cancellationToken)
        .ConfigureAwait(false);

      if (extra == null)
      {
        return;
      }

      if (this.MarketData == null)
      {
        this.MarketData = extra;
        return;
      }

      foreach (var listing in extra.Listings)
      {
        this.MarketData.Listings.Add(listing);
      }

      foreach (var history in extra.RecentHistory)
      {
        this.MarketData.RecentHistory.Add(history);
      }

      this.MarketData.Listings = this.MarketData.Listings
        .OrderBy(l => l.PricePerUnit)
        .Take(this.plugin.Config.ListingCount)
        .ToList();
      this.MarketData.RecentHistory = this.MarketData.RecentHistory
        .OrderByDescending(h => h.Timestamp)
        .Take(this.plugin.Config.HistoryCount)
        .ToList();
    }
  }
}
