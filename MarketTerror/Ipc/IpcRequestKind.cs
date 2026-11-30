// <copyright file="IpcRequestKind.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Ipc
{
  /// <summary>
  /// Which IPC call a buy request came from.
  /// </summary>
  internal enum IpcRequestKind
  {
    /// <summary>One listing, from <c>MarketTerror.BuyListing</c>.</summary>
    Listing,

    /// <summary>A batch of listings, from <c>MarketTerror.BuyListings</c>.</summary>
    Listings,

    /// <summary>Every listing of some items in one market, from <c>MarketTerror.BuyItems</c>.</summary>
    Items,
  }
}
