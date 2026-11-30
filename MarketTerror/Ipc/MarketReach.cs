// <copyright file="MarketReach.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Ipc
{
  using System;
  using System.Linq;
  using MarketTerror.Helpers;
  using MarketTerror.Models;
  using MarketTerror.Models.ShoppingList;
  using MarketTerror.Services;

  /// <summary>
  /// Turns the market names other plugins send into scopes, and says whether the character that is
  /// logged in can get to them.
  /// </summary>
  internal sealed class MarketReach
  {
    private readonly MarketTerrorPlugin plugin;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarketReach"/> class.
    /// </summary>
    /// <param name="plugin">The plugin instance.</param>
    public MarketReach(MarketTerrorPlugin plugin)
    {
      this.plugin = plugin ?? throw new ArgumentNullException(nameof(plugin));
    }

    /// <summary>
    /// Looks a public world up by name, ignoring case.
    /// </summary>
    /// <param name="name">The world name.</param>
    /// <returns>The world, or null when no public world is called that.</returns>
    public WorldEntry? FindWorld(string? name)
    {
      if (string.IsNullOrWhiteSpace(name))
      {
        return null;
      }

      return this.plugin.WorldCatalogue.Worlds.FirstOrDefault(w => SameName(w.Name, name));
    }

    /// <summary>
    /// Looks a scope up by the name of a world, a data centre or a region, in that order.
    /// </summary>
    /// <param name="name">The name, where case is ignored and spaces and hyphens count as the same.</param>
    /// <returns>The scope, or null when nothing is called that.</returns>
    /// <remarks>
    /// A data centre or region is anchored on the current world when the character stands inside it,
    /// and on its first world otherwise.
    /// </remarks>
    public ListingScope? Find(string? name)
    {
      var world = this.FindWorld(name);

      if (world != null)
      {
        return new ListingScope(world.Name, MarketScope.World);
      }

      if (string.IsNullOrWhiteSpace(name))
      {
        return null;
      }

      var worlds = this.plugin.WorldCatalogue.Worlds;
      var inDataCentre = worlds.Where(w => SameName(w.DataCentre, name)).ToArray();

      if (inDataCentre.Length > 0)
      {
        return new ListingScope(this.Anchor(inDataCentre), MarketScope.DataCentre);
      }

      var inRegion = worlds.Where(w => SameName(w.Region, name)).ToArray();

      if (inRegion.Length > 0)
      {
        return new ListingScope(this.Anchor(inRegion), MarketScope.Region);
      }

      return null;
    }

    /// <summary>
    /// Names a scope by the world, data centre or region it covers.
    /// </summary>
    /// <param name="scope">The scope to name.</param>
    /// <returns>The name.</returns>
    public string Name(ListingScope scope)
    {
      ArgumentNullException.ThrowIfNull(scope);

      var targets = scope.Targets(this.plugin.WorldCatalogue);

      return targets.Count > 0 ? targets[0] : scope.AnchorWorld;
    }

    /// <summary>
    /// Checks whether the character that is logged in can buy in a scope.
    /// </summary>
    /// <param name="scope">The scope to buy in.</param>
    /// <returns>An empty string when it can, otherwise why not.</returns>
    public string CanReach(ListingScope scope)
    {
      ArgumentNullException.ThrowIfNull(scope);

      var state = this.plugin.PlayerState;

      if (!this.plugin.ClientState.IsLoggedIn || !state.IsLoaded)
      {
        return "No character is logged in.";
      }

      var current = PlayerWorld.CurrentName(state);

      if (current.Length == 0)
      {
        return "The world this character is on is not known yet.";
      }

      if (scope.Level == MarketScope.World && string.Equals(scope.AnchorWorld, current, StringComparison.OrdinalIgnoreCase))
      {
        return string.Empty;
      }

      if (!this.plugin.IsLifestreamAvailable)
      {
        return $"Lifestream is not loaded, so this character can only buy on {current}.";
      }

      var home = this.plugin.WorldCatalogue.Find(PlayerWorld.HomeName(state));

      if (home == null)
      {
        return "The home world of this character is not known yet.";
      }

      var target = this.plugin.WorldCatalogue.Find(scope.AnchorWorld);

      if (target == null)
      {
        return $"{scope.AnchorWorld} is not a public world.";
      }

      // Oceania takes visitors from every region.
      if (string.Equals(home.Region, target.Region, StringComparison.Ordinal)
        || string.Equals(target.Region, WorldRegions.Oceania, StringComparison.Ordinal))
      {
        return string.Empty;
      }

      return $"{home.Name} is in {home.Region}; characters from there cannot travel to {target.Region}.";
    }

    private static bool SameName(string name, string asked)
    {
      return string.Equals(name.Replace('-', ' '), asked.Trim().Replace('-', ' '), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Picks the world a data centre or region scope is anchored on.
    /// </summary>
    /// <param name="worlds">Every world inside the data centre or region, at least one of them.</param>
    /// <returns>The current world when it is one of them, otherwise the first.</returns>
    private string Anchor(WorldEntry[] worlds)
    {
      var current = PlayerWorld.CurrentName(this.plugin.PlayerState);

      return worlds.FirstOrDefault(w => string.Equals(w.Name, current, StringComparison.OrdinalIgnoreCase))?.Name
        ?? worlds[0].Name;
    }
  }
}
