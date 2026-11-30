// <copyright file="IpcListingInput.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Ipc
{
  using System.Diagnostics.CodeAnalysis;

  /// <summary>
  /// One listing of the JSON array <c>MarketTerror.BuyListings</c> is handed.
  /// </summary>
  [SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the JSON deserializer")]
  internal sealed class IpcListingInput
  {
    /// <summary>Gets or sets the row id of the item.</summary>
    public uint ItemId { get; set; }

    /// <summary>Gets or sets the world the listing is on.</summary>
    public string World { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the listing is high quality.</summary>
    public bool Hq { get; set; }

    /// <summary>Gets or sets the exact stack size of the listing.</summary>
    public int Quantity { get; set; }

    /// <summary>Gets or sets the most a unit may cost, tax included.</summary>
    public long MaxUnitPrice { get; set; }
  }
}
