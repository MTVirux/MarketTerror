// <copyright file="IpcSkippedItem.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Ipc
{
  /// <summary>
  /// An item of an IPC items request that nothing was bought of before the buy run started.
  /// </summary>
  internal sealed class IpcSkippedItem
  {
    /// <summary>Gets the row id of the item.</summary>
    public uint ItemId { get; init; }

    /// <summary>Gets the name of the item.</summary>
    public string ItemName { get; init; } = string.Empty;

    /// <summary>Gets why the item was left out.</summary>
    public string Reason { get; init; } = string.Empty;
  }
}
