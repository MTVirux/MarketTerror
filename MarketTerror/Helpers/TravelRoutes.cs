// <copyright file="TravelRoutes.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Helpers
{
  using System;

  /// <summary>
  /// Picks the <see cref="TravelRoute"/> for a trip.
  /// </summary>
  internal static class TravelRoutes
  {
    /// <summary>
    /// Picks how to send the character to a world.
    /// </summary>
    /// <param name="lifestreamListsWorld">
    /// Whether Lifestream lists the world as one it can go to, or null when Lifestream could not be asked.
    /// </param>
    /// <param name="homeRegion">The region of the character's home world.</param>
    /// <param name="currentRegion">The region of the world the character is on.</param>
    /// <param name="targetRegion">The region of the world to go to.</param>
    /// <returns>The route to take.</returns>
    /// <remarks>
    /// Lifestream builds its world list from the home region and Oceania, so it rejects the North America
    /// and Europe trips the game opened on 1 December 2026 and its <c>/li</c> falls back to searching an
    /// aethernet shard by that name ("No destination ... found"). Those trips go as a data centre transfer
    /// instead. Anything Lifestream lists, or that cannot be judged, keeps the command it always used.
    /// </remarks>
    public static TravelRoute Pick(bool? lifestreamListsWorld, string homeRegion, string currentRegion, string targetRegion)
    {
      if (lifestreamListsWorld != false
        || string.IsNullOrEmpty(homeRegion)
        || string.IsNullOrEmpty(currentRegion)
        || string.IsNullOrEmpty(targetRegion)
        || string.Equals(currentRegion, targetRegion, StringComparison.Ordinal))
      {
        return TravelRoute.Command;
      }

      return WorldRegions.CanTravel(homeRegion, targetRegion) ? TravelRoute.DataCentreTransfer : TravelRoute.Unreachable;
    }
  }
}
