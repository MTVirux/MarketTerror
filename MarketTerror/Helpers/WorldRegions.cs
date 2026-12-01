// <copyright file="WorldRegions.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Helpers
{
  using System;
  using System.Collections.Generic;
  using System.Linq;

  /// <summary>
  /// The names Universalis knows the game regions by, and which of them a character can travel to.
  /// </summary>
  internal static class WorldRegions
  {
    /// <summary>
    /// The Japanese data centres.
    /// </summary>
    public const string Japan = "Japan";

    /// <summary>
    /// The North American data centres.
    /// </summary>
    public const string NorthAmerica = "North-America";

    /// <summary>
    /// The European data centres.
    /// </summary>
    public const string Europe = "Europe";

    /// <summary>
    /// The Oceanian data centre.
    /// </summary>
    public const string Oceania = "Oceania";

    /// <summary>
    /// The Chinese data centres.
    /// </summary>
    public const string China = "中国";

    /// <summary>
    /// The regions a character can travel to besides their own, by the region of their home world.
    /// A region missing from here only reaches itself.
    /// </summary>
    private static readonly Dictionary<string, string[]> TravelDestinations = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
      [NorthAmerica] = new[] { Europe, Oceania },
      [Europe] = new[] { NorthAmerica, Oceania },
      [Japan] = new[] { Oceania },
      [Oceania] = Array.Empty<string>(),
    };

    /// <summary>
    /// Resolves the name a region is queried by.
    /// </summary>
    /// <param name="regionRowId">The region row id of a data centre.</param>
    /// <returns>The region name, or an empty string when the region is unknown.</returns>
    public static string GetName(uint regionRowId)
    {
      return regionRowId switch
      {
        1 => Japan,
        2 => NorthAmerica,
        3 => Europe,
        4 => Oceania,
        5 => China,
        _ => string.Empty,
      };
    }

    /// <summary>
    /// Lists the regions a character can travel to besides their own.
    /// </summary>
    /// <param name="homeRegion">The region of the character's home world.</param>
    /// <returns>The other regions, or an empty list when there are none.</returns>
    public static IReadOnlyList<string> Destinations(string homeRegion)
    {
      return homeRegion != null && TravelDestinations.TryGetValue(homeRegion, out var destinations)
        ? destinations
        : Array.Empty<string>();
    }

    /// <summary>
    /// Lists every region a character can buy in.
    /// </summary>
    /// <param name="homeRegion">The region of the character's home world.</param>
    /// <returns>The home region first, then the ones it travels to.</returns>
    public static IReadOnlyList<string> Reach(string homeRegion)
    {
      return Destinations(homeRegion).Prepend(homeRegion).ToArray();
    }

    /// <summary>
    /// Checks whether a character can travel from their home region to another one.
    /// </summary>
    /// <param name="homeRegion">The region of the character's home world.</param>
    /// <param name="targetRegion">The region to travel to.</param>
    /// <returns>True for the home region itself and every region it travels to.</returns>
    public static bool CanTravel(string homeRegion, string targetRegion)
    {
      if (string.IsNullOrEmpty(homeRegion) || string.IsNullOrEmpty(targetRegion))
      {
        return false;
      }

      return string.Equals(homeRegion, targetRegion, StringComparison.Ordinal)
        || Destinations(homeRegion).Contains(targetRegion, StringComparer.Ordinal);
    }

    /// <summary>
    /// Picks the region a scope picker reaches across from a world.
    /// </summary>
    /// <param name="worldRegion">The region of the world the picker is anchored to.</param>
    /// <param name="homeRegion">The region of the character's home world, or an empty string when it is not known.</param>
    /// <returns>The world's own region, unless it is somewhere the character is visiting that cannot travel back to their home region.</returns>
    /// <remarks>
    /// A visitor standing on Oceania would otherwise have no entry left that prices their own region.
    /// </remarks>
    public static string ScopeRegion(string worldRegion, string homeRegion)
    {
      var visiting = !string.Equals(worldRegion, homeRegion, StringComparison.Ordinal)
        && CanTravel(homeRegion, worldRegion);

      return visiting && !CanTravel(worldRegion, homeRegion) ? homeRegion : worldRegion;
    }
  }
}
