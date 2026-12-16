// <copyright file="MarketTargets.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Helpers
{
  using System;
  using System.Collections.Generic;
  using System.Linq;
  using MarketTerror.Services;

  /// <summary>
  /// Compares the world, data centre and region names a market is queried by.
  /// </summary>
  /// <remarks>
  /// Two scopes filed under different worlds can query the very same markets - two worlds of one data
  /// centre at data centre scope, or a North American and a European world reaching across the regions
  /// they can travel to - so whether two of them are the same market is read off what they query, not
  /// off the world they were filed under.
  /// </remarks>
  internal static class MarketTargets
  {
    /// <summary>
    /// Checks whether two queries reach the same markets, in whatever order they name them.
    /// </summary>
    /// <param name="first">The world, data centre or region names of one query.</param>
    /// <param name="second">The names of the other.</param>
    /// <returns>True when both name the same markets and at least one of them.</returns>
    public static bool SameMarkets(IReadOnlyList<string> first, IReadOnlyList<string> second)
    {
      ArgumentNullException.ThrowIfNull(first);
      ArgumentNullException.ThrowIfNull(second);

      var names = new HashSet<string>(first, StringComparer.OrdinalIgnoreCase);

      return names.Count > 0 && names.SetEquals(second);
    }

    /// <summary>
    /// Checks whether a world's listings come back from a query.
    /// </summary>
    /// <param name="targets">The world, data centre or region names the query is made against.</param>
    /// <param name="world">The world to look for.</param>
    /// <returns>True when the query names the world, its data centre or its region.</returns>
    public static bool Reaches(IReadOnlyList<string> targets, WorldEntry world)
    {
      ArgumentNullException.ThrowIfNull(targets);
      ArgumentNullException.ThrowIfNull(world);

      return targets.Any(target =>
        string.Equals(target, world.Name, StringComparison.OrdinalIgnoreCase)
        || string.Equals(target, world.DataCentre, StringComparison.OrdinalIgnoreCase)
        || string.Equals(target, world.Region, StringComparison.OrdinalIgnoreCase));
    }
  }
}
