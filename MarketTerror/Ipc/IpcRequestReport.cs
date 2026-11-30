// <copyright file="IpcRequestReport.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Ipc
{
  using System;

  /// <summary>
  /// An IPC buy request as <c>MarketTerror.GetStatus</c> and <c>MarketTerror.GetResult</c> report it.
  /// </summary>
  internal sealed class IpcRequestReport
  {
    /// <summary>Gets the id the request was queued under.</summary>
    public int RequestId { get; init; }

    /// <summary>Gets which call the request came from.</summary>
    public IpcRequestKind Kind { get; init; }

    /// <summary>Gets where the request has got to.</summary>
    public IpcRequestState State { get; init; }

    /// <summary>Gets why the request stopped early or never ran, or an empty string.</summary>
    public string Error { get; init; } = string.Empty;

    /// <summary>Gets the world, data centre or region an items request buys in, or an empty string.</summary>
    public string Scope { get; init; } = string.Empty;

    /// <summary>Gets the most a unit may cost, or 0 when every listing names its own.</summary>
    public long MaxUnitPrice { get; init; }

    /// <summary>Gets the most the whole request may cost.</summary>
    public long MaxTotalSpend { get; init; }

    /// <summary>Gets the gil spent so far.</summary>
    public long Spent { get; init; }

    /// <summary>Gets how many listings are done with.</summary>
    public int Done { get; init; }

    /// <summary>Gets how many listings there are to get through.</summary>
    public int Total { get; init; }

    /// <summary>Gets the name of the item being bought right now, or an empty string.</summary>
    public string CurrentItem { get; init; } = string.Empty;

    /// <summary>Gets how many listings were bought.</summary>
    public int Bought { get; init; }

    /// <summary>Gets how many listings were not bought.</summary>
    public int Failed { get; init; }

    /// <summary>Gets how many listings were confirmed without the server saying whether they went through.</summary>
    public int Unconfirmed { get; init; }

    /// <summary>Gets every listing of the request.</summary>
    public IpcListingReport[] Listings { get; init; } = Array.Empty<IpcListingReport>();

    /// <summary>Gets the items of an items request that were left out before buying.</summary>
    public IpcSkippedItem[] Skipped { get; init; } = Array.Empty<IpcSkippedItem>();
  }
}
