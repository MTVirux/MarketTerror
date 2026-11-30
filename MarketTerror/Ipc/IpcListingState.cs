// <copyright file="IpcListingState.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Ipc
{
  /// <summary>
  /// How far one listing of an IPC buy request has got.
  /// </summary>
  internal enum IpcListingState
  {
    /// <summary>Not tried yet.</summary>
    Pending,

    /// <summary>Bought.</summary>
    Bought,

    /// <summary>Not bought; its reason says why.</summary>
    Failed,

    /// <summary>Confirmed, but the server never said whether it went through; counted as spent.</summary>
    Unconfirmed,
  }
}
