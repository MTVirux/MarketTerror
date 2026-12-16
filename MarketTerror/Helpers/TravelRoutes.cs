// <copyright file="TravelRoutes.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Helpers
{
  using System;
  using MarketTerror.Services;

  /// <summary>
  /// Picks the <see cref="TravelRoute"/> for a trip, and says why one that cannot be made is refused.
  /// </summary>
  internal static class TravelRoutes
  {
    /// <summary>
    /// The first Lifestream that travels between North America and Europe.
    /// </summary>
    public static readonly Version CrossRegionLifestream = new Version(2, 6, 1, 10);

    /// <summary>
    /// Picks how to send the character to a world.
    /// </summary>
    /// <param name="lifestreamListsWorld">
    /// Whether Lifestream lists the world as one it can go to, or null when Lifestream could not be asked.
    /// </param>
    /// <param name="homeRegion">The region of the character's home world, or an empty string when it is not known.</param>
    /// <param name="targetRegion">The region of the world to go to, or an empty string when it is not known.</param>
    /// <returns>The route to take.</returns>
    /// <remarks>
    /// <c>/li</c> only goes to the worlds Lifestream lists, and any other name falls through to its
    /// aethernet-shard search, which answers "Destination could not be found". Those lists are the data
    /// centre the character is on, the home region, Oceania and, from Lifestream 2.6.1.10 on, North
    /// America and Europe for each other. A world Lifestream does not list is never sent: going around
    /// its lists would not help, as the character select steps a cross-region visit needs arrived in the
    /// same release.
    /// </remarks>
    public static TravelRoute Pick(bool? lifestreamListsWorld, string homeRegion, string targetRegion)
    {
      if (lifestreamListsWorld != false)
      {
        return TravelRoute.Command;
      }

      if (string.IsNullOrEmpty(homeRegion) || string.IsNullOrEmpty(targetRegion))
      {
        return TravelRoute.NotListed;
      }

      if (!WorldRegions.CanTravel(homeRegion, targetRegion))
      {
        return TravelRoute.Unreachable;
      }

      // Every Lifestream lists the home region and Oceania, so only the regions added later point at an old one.
      var addedLater = !string.Equals(targetRegion, homeRegion, StringComparison.Ordinal)
        && !string.Equals(targetRegion, WorldRegions.Oceania, StringComparison.Ordinal);

      return addedLater ? TravelRoute.NeedsNewerLifestream : TravelRoute.NotListed;
    }

    /// <summary>
    /// Says why a trip is refused.
    /// </summary>
    /// <param name="route">The route <see cref="Pick"/> chose; anything but <see cref="TravelRoute.Command"/>.</param>
    /// <param name="worldName">The world the trip was for.</param>
    /// <param name="home">The character's home world, or null when it is not known.</param>
    /// <param name="target">The world the trip was for, or null when it is not a known public world.</param>
    /// <param name="lifestreamVersion">The version of Lifestream that is installed, or null when it is not known.</param>
    /// <returns>The reason, as a sentence.</returns>
    public static string Refusal(TravelRoute route, string worldName, WorldEntry? home, WorldEntry? target, Version? lifestreamVersion)
    {
      var homeRegion = home?.Region ?? "an unknown region";
      var targetRegion = target?.Region ?? "an unknown region";
      var lifestream = lifestreamVersion == null ? "Lifestream" : $"Lifestream {lifestreamVersion}";

      return route switch
      {
        TravelRoute.Unreachable =>
          $"{home?.Name} is in {homeRegion}, and characters from there cannot travel to {targetRegion}.",
        TravelRoute.NeedsNewerLifestream =>
          $"{lifestream} has no route from {homeRegion} to {target?.DataCentre} in {targetRegion}. "
            + $"Update Lifestream: travel between North America and Europe needs {CrossRegionLifestream} or later.",
        _ => $"Lifestream does not list {worldName} among the worlds it can travel to right now.",
      };
    }
  }
}
