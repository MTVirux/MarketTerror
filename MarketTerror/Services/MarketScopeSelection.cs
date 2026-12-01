// <copyright file="MarketScopeSelection.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Services
{
  using System;
  using System.Collections.Generic;
  using System.Linq;
  using Dalamud.Game.Text;
  using MarketTerror.Extensions;
  using MarketTerror.Helpers;
  using MarketTerror.Models;
  using MarketTerror.Models.ShoppingList;

  /// <summary>
  /// A world to price around and how wide to reach from it, as the two pickers a window shows.
  /// </summary>
  /// <remarks>
  /// The world picker overrides what the scope picker is anchored to: the scope entries always name
  /// the picked world's data centre, list that data centre's worlds underneath, and reach across its
  /// region - or the character's home region, when the picked world is on a region the character can
  /// visit but that cannot travel back to theirs, such as Oceania.
  /// </remarks>
  public abstract class MarketScopeSelection
  {
    private readonly List<ScopeOption> options = new List<ScopeOption>();

    private string currentWorld = string.Empty;

    private string homeWorld = string.Empty;

    private string builtAnchor = string.Empty;

    private string builtMarker = string.Empty;

    private string builtRegion = string.Empty;

    private bool built;

    private int selectedIndex = -1;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarketScopeSelection"/> class.
    /// </summary>
    /// <param name="plugin">The plugin instance.</param>
    protected MarketScopeSelection(MarketTerrorPlugin plugin)
    {
      this.Plugin = plugin ?? throw new ArgumentNullException(nameof(plugin));
    }

    /// <summary>
    /// Gets every world the picker can be pointed at.
    /// </summary>
    public IReadOnlyList<WorldEntry> Worlds => this.Plugin.WorldCatalogue.Worlds;

    /// <summary>
    /// Gets the entries of the scope picker, widest reach first.
    /// </summary>
    public IReadOnlyList<ScopeOption> Options
    {
      get
      {
        this.EnsureOptions();
        return this.options;
      }
    }

    /// <summary>
    /// Gets the index of the selected scope entry, or -1 when nothing is selected yet.
    /// </summary>
    public int SelectedIndex
    {
      get
      {
        this.EnsureOptions();
        return this.selectedIndex;
      }
    }

    /// <summary>
    /// Gets the selected scope entry, or null when nothing is selected yet.
    /// </summary>
    public ScopeOption? Selected
    {
      get
      {
        var index = this.SelectedIndex;
        return index >= 0 ? this.options[index] : null;
      }
    }

    /// <summary>
    /// Gets a value indicating whether a scope is selected.
    /// </summary>
    public bool HasSelection => this.SelectedIndex >= 0;

    /// <summary>
    /// Gets the name of the world the scopes are anchored to, or an empty string while none is known.
    /// </summary>
    public string SelectedWorld => this.SelectedEntry?.Name ?? string.Empty;

    /// <summary>
    /// Gets the label of the selected scope entry.
    /// </summary>
    public string SelectedDisplayName => this.Selected?.Display ?? string.Empty;

    /// <summary>
    /// Gets how wide the selected entry reaches.
    /// </summary>
    public MarketScope Scope => this.Selected?.Scope ?? MarketScope.World;

    /// <summary>
    /// Gets the world, data centre or region names that market data is queried for.
    /// </summary>
    public IReadOnlyList<string> QueryTargets => this.Selected?.Targets ?? Array.Empty<string>();

    /// <summary>
    /// Gets the name a single Universalis call is made against.
    /// </summary>
    public string QueryTarget => this.Selected?.Query ?? string.Empty;

    /// <summary>
    /// Gets a value indicating whether the selection spans more than one world, so listings carry their own world name.
    /// </summary>
    public bool IsMultiWorld => this.Scope != MarketScope.World;

    /// <summary>
    /// Gets a value indicating whether the selection spans more than one data centre.
    /// </summary>
    public bool IsRegionWide => this.Scope is MarketScope.Region or MarketScope.RegionWithTravel;

    /// <summary>
    /// Gets the world the character is on, which the picker falls back to and is marked with.
    /// </summary>
    /// <remarks>
    /// The last world seen is kept while nobody is logged in, so the marker does not blink away
    /// across a world visit or a zone change.
    /// </remarks>
    public string DefaultWorld
    {
      get
      {
        var world = PlayerWorld.CurrentName(this.Plugin.PlayerState);

        if (world.Length > 0)
        {
          this.currentWorld = world;
        }

        if (this.currentWorld.Length > 0)
        {
          return this.currentWorld;
        }

#if DEBUG
        // Nothing is logged in, so give the picker something to draw.
        var worlds = this.Worlds;

        return worlds.Count > 0 ? worlds[0].Name : string.Empty;
#else
        return string.Empty;
#endif
      }
    }

    /// <summary>
    /// Gets or sets the stored name of the anchor world.
    /// </summary>
    protected abstract string StoredWorld { get; set; }

    /// <summary>
    /// Gets or sets the stored reach.
    /// </summary>
    protected abstract MarketScope StoredScope { get; set; }

    /// <summary>
    /// Gets the anchor world, falling back to <see cref="DefaultWorld"/> the first time it is known.
    /// </summary>
    /// <remarks>
    /// With world overrides turned off the anchor is pulled back to the character's own data centre, so
    /// the scope picker still reaches every world around them but never anywhere further out.
    /// </remarks>
    protected WorldEntry? SelectedEntry
    {
      get
      {
        var stored = this.Plugin.WorldCatalogue.Find(this.StoredWorld);

        if (this.Plugin.Config.WorldOverridesEnabled)
        {
          return stored ?? this.ApplyDefaultWorld();
        }

        var current = this.Plugin.WorldCatalogue.Find(this.DefaultWorld);

        if (current == null)
        {
          return stored;
        }

        return stored != null && string.Equals(stored.DataCentre, current.DataCentre, StringComparison.Ordinal)
          ? stored
          : this.ApplyDefaultWorld();
      }
    }

    /// <summary>
    /// Gets the plugin instance.
    /// </summary>
    protected MarketTerrorPlugin Plugin { get; }

    /// <summary>
    /// Gets the world the character was made on, which the region entries are named after while
    /// the anchor sits on a region that cannot travel back to it.
    /// </summary>
    /// <remarks>The last one seen is kept while nobody is logged in, the same way <see cref="DefaultWorld"/> is.</remarks>
    private string HomeWorld
    {
      get
      {
        var world = PlayerWorld.HomeName(this.Plugin.PlayerState);

        if (world.Length > 0)
        {
          this.homeWorld = world;
        }

        return this.homeWorld;
      }
    }

    /// <summary>
    /// Anchors the scopes on another world.
    /// </summary>
    /// <param name="worldName">The world name.</param>
    public void SelectWorld(string worldName)
    {
      if (string.Equals(this.StoredWorld, worldName, StringComparison.Ordinal) ||
          this.Plugin.WorldCatalogue.Find(worldName) == null)
      {
        return;
      }

      this.StoredWorld = worldName;
      this.Save();
    }

    /// <summary>
    /// Anchors the scopes back on <see cref="DefaultWorld"/>, when it is known.
    /// </summary>
    public void SelectDefaultWorld()
    {
      this.ApplyDefaultWorld();
    }

    /// <summary>
    /// Selects a scope entry, moving the anchor along with it when the entry names a single world.
    /// </summary>
    /// <param name="index">The index into <see cref="Options"/>.</param>
    public void Select(int index)
    {
      this.EnsureOptions();

      if (index < 0 || index >= this.options.Count)
      {
        return;
      }

      var option = this.options[index];
      this.selectedIndex = index;

      var changed = this.StoredScope != option.Scope;
      this.StoredScope = option.Scope;

      if (option.Scope == MarketScope.World &&
          !string.Equals(this.StoredWorld, option.Query, StringComparison.Ordinal))
      {
        this.StoredWorld = option.Query;
        changed = true;
      }

      if (changed)
      {
        this.Save();
      }
    }

    /// <summary>
    /// Names the market the selection stands for, as something an entry can be filed under.
    /// </summary>
    /// <returns>
    /// The scope, whose own <see cref="ListingScope.Targets"/> name the same markets
    /// <see cref="QueryTargets"/> does.
    /// </returns>
    /// <remarks>
    /// A stored scope reads its region off its own anchor world, so an anchor the picker names the home
    /// region for is pulled back to the character's home world for the region entries - otherwise the
    /// entry would price the visited region while the picker was naming the home one.
    /// </remarks>
    public ListingScope ToListingScope()
    {
      var level = this.Scope;
      var anchor = this.SelectedEntry;

      if (anchor == null)
      {
        return new ListingScope(string.Empty, level);
      }

      var regionWide = level is MarketScope.Region or MarketScope.RegionWithTravel;

      if (regionWide && !string.Equals(this.RegionFor(anchor), anchor.Region, StringComparison.Ordinal))
      {
        anchor = this.Plugin.WorldCatalogue.Find(this.HomeWorld) ?? anchor;
      }

      return new ListingScope(anchor.Name, level);
    }

    /// <summary>
    /// Forces the scope entries to be rebuilt, after something they are named for has moved.
    /// </summary>
    protected void InvalidateOptions()
    {
      this.built = false;
    }

    /// <summary>
    /// Writes the selection out after it moved.
    /// </summary>
    protected virtual void Save()
    {
      this.InvalidateOptions();
      this.Plugin.PluginInterface.SavePluginConfig(this.Plugin.Config);
    }

    private static IEnumerable<ScopeOption> BuildOptions(WorldCatalogue catalogue, WorldEntry anchor, string region, string marked)
    {
      // A region that travels nowhere else already reaches everything at plain region scope.
      if (WorldRegions.Destinations(region).Count > 0)
      {
        yield return new ScopeOption(MarketScope.RegionWithTravel, WorldRegions.Reach(region));
      }

      yield return new ScopeOption(MarketScope.Region, new[] { region });
      yield return new ScopeOption(MarketScope.DataCentre, new[] { anchor.DataCentre });

      foreach (var world in catalogue.InDataCentre(anchor.DataCentre))
      {
        var display = string.Equals(world.Name, marked, StringComparison.Ordinal)
          ? $"{world.Name} {SeIconChar.Hyadelyn.ToChar()}"
          : null;

        yield return new ScopeOption(MarketScope.World, new[] { world.Name }, display);
      }
    }

    private void EnsureOptions()
    {
      var anchor = this.SelectedEntry;
      var anchorName = anchor?.Name ?? string.Empty;
      var marker = this.DefaultWorld;
      var region = anchor != null ? this.RegionFor(anchor) : string.Empty;

      if (this.built &&
          string.Equals(this.builtAnchor, anchorName, StringComparison.Ordinal) &&
          string.Equals(this.builtMarker, marker, StringComparison.Ordinal) &&
          string.Equals(this.builtRegion, region, StringComparison.Ordinal))
      {
        return;
      }

      this.built = true;
      this.builtAnchor = anchorName;
      this.builtMarker = marker;
      this.builtRegion = region;
      this.options.Clear();

      if (anchor != null)
      {
        this.options.AddRange(BuildOptions(this.Plugin.WorldCatalogue, anchor, region, marker));
      }

      this.selectedIndex = this.RestoreSelection(anchor);
    }

    /// <summary>
    /// Names the region the entries reach across. A visitor standing on a region that cannot
    /// travel back to theirs keeps their own region in the picker, while the data centre and world
    /// entries stay on the one they are visiting.
    /// </summary>
    /// <param name="anchor">The world the scopes are anchored to.</param>
    /// <returns>The region name.</returns>
    private string RegionFor(WorldEntry anchor)
    {
      var home = this.Plugin.WorldCatalogue.Find(this.HomeWorld)?.Region ?? string.Empty;

      return WorldRegions.ScopeRegion(anchor.Region, home);
    }

    private int RestoreSelection(WorldEntry? anchor)
    {
      if (anchor == null)
      {
        return -1;
      }

      var stored = this.StoredScope;

      // A region that travels nowhere else has no travel entry, so it settles for the plain one.
      if (stored == MarketScope.RegionWithTravel && !this.options.Any(o => o.Scope == stored))
      {
        stored = MarketScope.Region;
      }

      var index = this.IndexOf(stored);

      return index >= 0 ? index : this.IndexOf(MarketScope.World);
    }

    private int IndexOf(MarketScope scope)
    {
      if (scope != MarketScope.World)
      {
        return this.options.FindIndex(o => o.Scope == scope);
      }

      var anchor = this.StoredWorld;

      return this.options.FindIndex(o =>
        o.Scope == MarketScope.World && string.Equals(o.Query, anchor, StringComparison.Ordinal));
    }

    private WorldEntry? ApplyDefaultWorld()
    {
      var entry = this.Plugin.WorldCatalogue.Find(this.DefaultWorld);

      if (entry == null || string.Equals(this.StoredWorld, entry.Name, StringComparison.Ordinal))
      {
        return entry;
      }

      this.StoredWorld = entry.Name;
      this.Save();

      return entry;
    }
  }
}
