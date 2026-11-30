// <copyright file="IpcListingReport.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Ipc
{
  /// <summary>
  /// One listing of an IPC buy request and how buying it went, as the IPC reports it.
  /// </summary>
  internal sealed class IpcListingReport
  {
    /// <summary>Gets the row id of the item.</summary>
    public uint ItemId { get; init; }

    /// <summary>Gets the name of the item.</summary>
    public string ItemName { get; init; } = string.Empty;

    /// <summary>Gets the world the listing is on.</summary>
    public string World { get; init; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the listing is high quality, which is what was actually bought once it is bought.</summary>
    public bool Hq { get; set; }

    /// <summary>Gets or sets the stack size, which is what was actually bought once the listing is bought.</summary>
    public long Quantity { get; set; }

    /// <summary>Gets the most a unit may cost, tax included.</summary>
    public double MaxUnitPrice { get; init; }

    /// <summary>Gets or sets how far the listing has got.</summary>
    public IpcListingState State { get; set; }

    /// <summary>Gets or sets what was paid per unit, tax included, or 0 when nothing was bought.</summary>
    public double UnitPrice { get; set; }

    /// <summary>Gets or sets what was paid for the whole stack, tax included, or 0 when nothing was bought.</summary>
    public long TotalPaid { get; set; }

    /// <summary>Gets or sets why the listing was not bought, or an empty string.</summary>
    public string Reason { get; set; } = string.Empty;
  }
}
