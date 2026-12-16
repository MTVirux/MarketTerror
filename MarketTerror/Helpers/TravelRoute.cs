// <copyright file="TravelRoute.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Helpers
{
  /// <summary>
  /// How a trip to another world's market board is handed to Lifestream.
  /// </summary>
  internal enum TravelRoute
  {
    /// <summary>
    /// The <c>/li &lt;world&gt; mb</c> command, which only goes to the worlds Lifestream lists.
    /// </summary>
    Command,

    /// <summary>
    /// A data centre transfer asked for through IPC, for a world in a region the game allows but Lifestream does not list.
    /// </summary>
    DataCentreTransfer,

    /// <summary>
    /// Nowhere: the character's home region cannot travel to the world's region.
    /// </summary>
    Unreachable,
  }
}
