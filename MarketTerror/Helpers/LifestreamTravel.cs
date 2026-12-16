// <copyright file="LifestreamTravel.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Helpers
{
  using System;
  using System.Diagnostics.CodeAnalysis;
  using Dalamud.Plugin.Ipc;

  /// <summary>
  /// Sends the character to a world's market board through Lifestream's <c>/li &lt;world&gt; mb</c>.
  /// </summary>
  /// <remarks>
  /// Lifestream only goes to the worlds its own lists hold, and a name it does not hold falls through to its
  /// aethernet-shard search, which answers "Destination could not be found" without saying why. So those
  /// lists are asked first, through the IPC Lifestream reads them with, and a trip it would refuse is
  /// explained in chat instead of sent.
  /// </remarks>
  public sealed class LifestreamTravel
  {
    private readonly MarketTerrorPlugin plugin;

    private readonly ICallGateSubscriber<string, bool> canVisitSameDc;

    private readonly ICallGateSubscriber<string, bool> canVisitCrossDc;

    /// <summary>
    /// Initializes a new instance of the <see cref="LifestreamTravel"/> class.
    /// </summary>
    /// <param name="plugin">The plugin instance.</param>
    public LifestreamTravel(MarketTerrorPlugin plugin)
    {
      this.plugin = plugin ?? throw new ArgumentNullException(nameof(plugin));

      var pi = plugin.PluginInterface;
      this.canVisitSameDc = pi.GetIpcSubscriber<string, bool>("Lifestream.CanVisitSameDC");
      this.canVisitCrossDc = pi.GetIpcSubscriber<string, bool>("Lifestream.CanVisitCrossDC");
    }

    /// <summary>
    /// Starts a trip to a world's market board.
    /// </summary>
    /// <param name="worldName">The world to go to.</param>
    /// <returns>True when the trip was handed to Lifestream, false when Lifestream cannot make it, which is said in chat.</returns>
    public bool TravelToMarketBoard(string worldName)
    {
      var catalogue = this.plugin.WorldCatalogue;
      var home = catalogue.Find(PlayerWorld.HomeName(this.plugin.PlayerState));
      var target = catalogue.Find(worldName);

      var route = TravelRoutes.Pick(
        this.LifestreamListsWorld(target?.Name ?? worldName),
        home?.Region ?? string.Empty,
        target?.Region ?? string.Empty);

      this.plugin.Log.Debug($"Market board travel to \"{worldName}\" goes by {route}");

      if (route == TravelRoute.Command)
      {
        this.plugin.CommandManager.ProcessCommand($"/li {worldName} mb");
        return true;
      }

      var reason = TravelRoutes.Refusal(route, worldName, home, target, this.plugin.LifestreamVersion);

      this.plugin.Log.Information($"Did not send /li {worldName} mb: {reason}");
      this.plugin.ChatGui.PrintError($"MarketTerror: cannot travel to {worldName}. {reason}");
      return false;
    }

    /// <summary>
    /// Asks Lifestream whether its <c>/li</c> command can go to a world.
    /// </summary>
    /// <param name="worldName">The world, spelt as the game spells it.</param>
    /// <returns>Whether Lifestream lists the world, or null when it could not be asked.</returns>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A Lifestream that cannot be asked keeps the /li command it always used")]
    private bool? LifestreamListsWorld(string worldName)
    {
      try
      {
        return this.canVisitSameDc.InvokeFunc(worldName) || this.canVisitCrossDc.InvokeFunc(worldName);
      }
      catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
      {
        this.plugin.Log.Debug($"Could not ask Lifestream whether it can go to {worldName}: {ex.Message}");
        return null;
      }
    }
  }
}
