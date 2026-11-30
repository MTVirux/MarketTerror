// <copyright file="IpcRequestState.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Ipc
{
  /// <summary>
  /// Where an IPC buy request has got to.
  /// </summary>
  internal enum IpcRequestState
  {
    /// <summary>Waiting for its turn.</summary>
    Queued,

    /// <summary>Having its items priced against Universalis.</summary>
    Scanning,

    /// <summary>Buying off the Market Board.</summary>
    Buying,

    /// <summary>Ran to the end; its listings say what was bought and what was not.</summary>
    Completed,

    /// <summary>Cancelled through the IPC, or by the player.</summary>
    Cancelled,

    /// <summary>Could not run, or stopped early; its error says why.</summary>
    Failed,
  }
}
