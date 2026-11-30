// <copyright file="IpcBuyRequest.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Ipc
{
  using System;
  using System.Collections.Generic;
  using System.Globalization;
  using System.Linq;
  using MarketTerror.Models.ShoppingList;
  using MarketTerror.Services;

  /// <summary>
  /// One purchase another plugin asked for through the IPC, from the call that queued it to how it ended.
  /// </summary>
  /// <remarks>
  /// Its entries are made for the request alone and are never put on the shopping list.
  /// </remarks>
  internal sealed class IpcBuyRequest
  {
    /// <summary>
    /// The report of each listing being bought, by the resolved listing the buyer reports on.
    /// </summary>
    private readonly Dictionary<ResolvedListing, IpcListingReport> byListing = new Dictionary<ResolvedListing, IpcListingReport>();

    private readonly List<IpcListingReport> listings = new List<IpcListingReport>();

    private readonly List<IpcSkippedItem> skipped = new List<IpcSkippedItem>();

    /// <summary>
    /// Initializes a new instance of the <see cref="IpcBuyRequest"/> class.
    /// </summary>
    /// <param name="kind">Which call the request came from.</param>
    /// <param name="entries">The entries to buy, made for this request alone.</param>
    public IpcBuyRequest(IpcRequestKind kind, IReadOnlyList<ListingEntry> entries)
    {
      this.Kind = kind;
      this.Entries = entries ?? throw new ArgumentNullException(nameof(entries));

      // A listing request knows its listings from the start; an items request only once they are priced.
      if (kind != IpcRequestKind.Items)
      {
        foreach (var entry in entries)
        {
          this.Track(entry, entry.Matches[0]);
        }
      }
    }

    /// <summary>Gets or sets the id the request was queued under.</summary>
    public int Id { get; set; }

    /// <summary>Gets which call the request came from.</summary>
    public IpcRequestKind Kind { get; }

    /// <summary>Gets or sets where the request has got to.</summary>
    public IpcRequestState State { get; set; }

    /// <summary>Gets or sets why the request stopped early or never ran, or an empty string.</summary>
    public string Error { get; set; } = string.Empty;

    /// <summary>Gets the world, data centre or region an items request buys in, or an empty string.</summary>
    public string ScopeName { get; init; } = string.Empty;

    /// <summary>Gets the most a unit may cost, tax included, or 0 when every listing names its own.</summary>
    public long MaxUnitPrice { get; init; }

    /// <summary>Gets the most the whole request may cost, tax included.</summary>
    public long MaxTotalSpend { get; init; }

    /// <summary>Gets the spend cap the buy run is started with, or 0 for none.</summary>
    /// <remarks>
    /// A single listing is already held to its own total by the purchase, and the buyer's cap keeps a
    /// gil of headroom for rounding that would turn that exact total away.
    /// </remarks>
    public double SpendCap => this.Kind == IpcRequestKind.Listing ? 0 : this.MaxTotalSpend;

    /// <summary>Gets the gil spent so far.</summary>
    public double Spent { get; private set; }

    /// <summary>Gets the entries the request buys.</summary>
    public IReadOnlyList<ListingEntry> Entries { get; }

    /// <summary>Gets or sets a value indicating whether the request has been asked to stop.</summary>
    public bool CancelRequested { get; set; }

    /// <summary>Gets or sets why the request has to stop and fail, or an empty string.</summary>
    public string StopError { get; set; } = string.Empty;

    /// <summary>Gets or sets the content id of the character the request started on, or 0 before it starts.</summary>
    public ulong ContentId { get; set; }

    /// <summary>Gets or sets a value indicating whether an items request has been priced and is waiting to buy.</summary>
    public bool Priced { get; set; }

    /// <summary>
    /// Writes the chat line that tells the player another plugin is making Market Terror buy.
    /// </summary>
    /// <returns>The line.</returns>
    public string Announcement()
    {
      return $"Another plugin asked Market Terror to buy {this.Describe()}, spending at most {Gil(this.MaxTotalSpend)} gil (request {this.Id}).";
    }

    /// <summary>
    /// Starts reporting on a listing the buy run is going to try.
    /// </summary>
    /// <param name="entry">The entry the listing belongs to.</param>
    /// <param name="listing">The listing.</param>
    public void Track(ListingEntry entry, ResolvedListing listing)
    {
      ArgumentNullException.ThrowIfNull(entry);
      ArgumentNullException.ThrowIfNull(listing);

      var report = new IpcListingReport
      {
        ItemId = entry.SourceItem.RowId,
        ItemName = entry.SourceItem.Name.ExtractText(),
        World = listing.World,
        Hq = listing.Hq,
        Quantity = listing.Quantity,
        MaxUnitPrice = listing.Price,
      };

      this.listings.Add(report);
      this.byListing[listing] = report;
    }

    /// <summary>
    /// Records that an item of an items request is left out of the buy run.
    /// </summary>
    /// <param name="entry">The item's entry.</param>
    /// <param name="reason">Why it is left out.</param>
    public void Skip(ListingEntry entry, string reason)
    {
      ArgumentNullException.ThrowIfNull(entry);

      this.skipped.Add(new IpcSkippedItem
      {
        ItemId = entry.SourceItem.RowId,
        ItemName = entry.SourceItem.Name.ExtractText(),
        Reason = reason,
      });
    }

    /// <summary>
    /// Records that the price scan found nothing of an item to buy.
    /// </summary>
    /// <param name="entry">The item's entry.</param>
    public void SkipUnlisted(ListingEntry entry)
    {
      this.Skip(entry, $"nothing listed at or under {Gil(this.MaxUnitPrice)} gil in {this.ScopeName}");
    }

    /// <summary>
    /// Records how the buyer's attempt at one of the request's listings ended.
    /// </summary>
    /// <param name="listing">The listing the buyer tried.</param>
    /// <param name="result">How it ended.</param>
    /// <returns>The listing's report, or null when the listing is not one of the request's.</returns>
    public IpcListingReport? Record(ResolvedListing listing, BuyResult result)
    {
      ArgumentNullException.ThrowIfNull(result);

      if (!this.byListing.TryGetValue(listing, out var report))
      {
        return null;
      }

      if (result.Success || result.Unconfirmed)
      {
        report.State = result.Success ? IpcListingState.Bought : IpcListingState.Unconfirmed;
        report.Quantity = result.Quantity;
        report.Hq = result.Hq;
        report.UnitPrice = result.UnitPrice;
        report.TotalPaid = (long)Math.Round(result.Total, MidpointRounding.AwayFromZero);
        report.Reason = result.Reason;
        this.Spent += result.Total;
      }
      else
      {
        report.State = IpcListingState.Failed;
        report.Reason = result.Reason;
      }

      return report;
    }

    /// <summary>
    /// Marks a listing failed without the buyer having tried it.
    /// </summary>
    /// <param name="listing">The listing.</param>
    /// <param name="reason">Why it failed.</param>
    /// <returns>The listing's report, or null when the listing is not one of the request's.</returns>
    public IpcListingReport? Fail(ResolvedListing listing, string reason)
    {
      if (!this.byListing.TryGetValue(listing, out var report))
      {
        return null;
      }

      report.State = IpcListingState.Failed;
      report.Reason = reason;
      return report;
    }

    /// <summary>
    /// Marks every listing that was never tried as failed.
    /// </summary>
    /// <param name="reason">Why they failed.</param>
    /// <returns>The reports that were marked.</returns>
    public IpcListingReport[] FailPending(string reason)
    {
      var pending = this.listings.Where(l => l.State == IpcListingState.Pending).ToArray();

      foreach (var report in pending)
      {
        report.State = IpcListingState.Failed;
        report.Reason = reason;
      }

      return pending;
    }

    /// <summary>
    /// Sums up why the request's listings failed, for a request none of whose listings could be tried.
    /// </summary>
    /// <returns>Every distinct reason, one after the other.</returns>
    public string FailureSummary()
    {
      var reasons = this.listings
        .Where(l => l.State == IpcListingState.Failed && l.Reason.Length > 0)
        .Select(l => l.Reason)
        .Distinct(StringComparer.Ordinal);

      return string.Join(" ", reasons);
    }

    /// <summary>
    /// Builds what the IPC reports about the request.
    /// </summary>
    /// <param name="buyer">The buyer, which has the progress while the request is buying.</param>
    /// <returns>The report.</returns>
    public IpcRequestReport Report(ShoppingListBuyer buyer)
    {
      ArgumentNullException.ThrowIfNull(buyer);

      var buying = this.State == IpcRequestState.Buying;

      return new IpcRequestReport
      {
        RequestId = this.Id,
        Kind = this.Kind,
        State = this.State,
        Error = this.Error,
        Scope = this.ScopeName,
        MaxUnitPrice = this.MaxUnitPrice,
        MaxTotalSpend = this.MaxTotalSpend,
        Spent = (long)Math.Round(this.Spent, MidpointRounding.AwayFromZero),
        Done = buying ? buyer.Done : this.listings.Count(l => l.State != IpcListingState.Pending),
        Total = buying ? buyer.Total : this.listings.Count,
        CurrentItem = buying ? buyer.CurrentItemName : string.Empty,
        Bought = this.listings.Count(l => l.State == IpcListingState.Bought),
        Failed = this.listings.Count(l => l.State == IpcListingState.Failed),
        Unconfirmed = this.listings.Count(l => l.State == IpcListingState.Unconfirmed),
        Listings = this.listings.ToArray(),
        Skipped = this.skipped.ToArray(),
      };
    }

    private static string Gil(double value)
    {
      return value.ToString("N0", CultureInfo.CurrentCulture);
    }

    /// <summary>
    /// Says what the request is buying, short enough for one chat line.
    /// </summary>
    /// <returns>The description.</returns>
    private string Describe()
    {
      if (this.Kind == IpcRequestKind.Items)
      {
        var what = this.Entries.Count == 1
          ? this.Entries[0].SourceItem.Name.ExtractText()
          : $"{this.Entries.Count} items";

        return $"{what} in {this.ScopeName} at up to {Gil(this.MaxUnitPrice)} gil each";
      }

      if (this.listings.Count == 1)
      {
        var only = this.listings[0];
        var quality = only.Hq ? "HQ" : "NQ";

        return $"{only.ItemName} x{only.Quantity} {quality} on {only.World} at up to {Gil(only.MaxUnitPrice)} gil each";
      }

      return $"{this.listings.Count} listings";
    }
  }
}
