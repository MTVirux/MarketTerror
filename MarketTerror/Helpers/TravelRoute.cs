// <copyright file="TravelRoute.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Helpers
{
  /// <summary>
  /// Whether a trip to another world's market board can be handed to Lifestream, and why not when it cannot.
  /// </summary>
  internal enum TravelRoute
  {
    /// <summary>
    /// The <c>/li &lt;world&gt; mb</c> command: Lifestream lists the world, or could not be asked.
    /// </summary>
    Command,

    /// <summary>
    /// Nowhere: the character's home region cannot travel to the world's region.
    /// </summary>
    Unreachable,

    /// <summary>
    /// Nowhere yet: the game allows the trip, but the Lifestream that is installed predates it. Lifestream
    /// before 2.6.1.10 only knew the home region and Oceania, so it had no route between North America and Europe.
    /// </summary>
    NeedsNewerLifestream,

    /// <summary>
    /// Nowhere: Lifestream does not list the world, for a reason the region rules do not explain.
    /// </summary>
    NotListed,
  }
}
