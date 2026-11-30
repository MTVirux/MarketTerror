// <copyright file="IpcStatusReport.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Ipc
{
  /// <summary>
  /// What <c>MarketTerror.GetStatus</c> reports.
  /// </summary>
  internal sealed class IpcStatusReport
  {
    /// <summary>Gets a value indicating whether other plugins may buy through the IPC.</summary>
    public bool Enabled { get; init; }

    /// <summary>Gets a value indicating whether an IPC request is queued or running.</summary>
    public bool Running { get; init; }

    /// <summary>Gets how many IPC requests are waiting for their turn.</summary>
    public int Queued { get; init; }

    /// <summary>Gets the request that is running, or null.</summary>
    public IpcRequestReport? Request { get; init; }
  }
}
