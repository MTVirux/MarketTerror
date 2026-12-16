// <copyright file="LifestreamTravel.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Helpers
{
  using System;
  using System.Diagnostics.CodeAnalysis;
  using Dalamud.Plugin.Ipc;
  using Dalamud.Plugin.Services;
  using MarketTerror.Services;

  /// <summary>
  /// Sends the character to a world's market board through Lifestream.
  /// </summary>
  /// <remarks>
  /// Most trips are the <c>/li &lt;world&gt; mb</c> command. Lifestream only resolves that for the worlds it
  /// lists, though, and those leave out the regions the character can only reach by data centre travel to
  /// another region (North America and Europe to each other). Such a trip is asked for through Lifestream's
  /// <c>TPAndChangeWorld</c> IPC, which takes the world as it is, and the market board leg the command would
  /// have run is sent as <c>/li mb</c> once the character has arrived.
  /// </remarks>
  public sealed class LifestreamTravel : IDisposable
  {
    /// <summary>
    /// The Ul'dah aetheryte, the gateway Lifestream uses for <c>/li &lt;world&gt; mb</c> (its <c>WorldChangeAetheryte.Uldah</c>).
    /// </summary>
    private const int UldahGateway = 9;

    /// <summary>
    /// How long a data centre transfer may take, queues included, before the market board leg is given up.
    /// </summary>
    private const long ArrivalTimeoutMs = 30 * 60 * 1000;

    /// <summary>
    /// How long the character has to stand still on the target world before the market board leg is sent.
    /// </summary>
    private const long ArrivalSettleMs = 1500;

    /// <summary>
    /// How long to wait for a market board leg to take before sending it again.
    /// </summary>
    private const long ShortcutRetryMs = 5000;

    /// <summary>
    /// How many times the market board leg is sent before it is given up.
    /// </summary>
    private const int MaxShortcutAttempts = 3;

    /// <summary>
    /// How long Lifestream has to start a requested transfer; one it refused (data centre travel switched
    /// off in its settings, say) never makes it busy.
    /// </summary>
    private const long TransferStartMs = 10000;

    private readonly MarketTerrorPlugin plugin;

    private readonly ICallGateSubscriber<string, bool> canVisitSameDc;

    private readonly ICallGateSubscriber<string, bool> canVisitCrossDc;

    private readonly ICallGateSubscriber<string, bool, string?, bool, int?, bool?, bool?, object> tpAndChangeWorld;

    private readonly ICallGateSubscriber<bool> isBusy;

    private string pendingWorld = string.Empty;

    private ulong pendingContentId;

    private long pendingDeadlineTick;

    private long transferStartDeadlineTick;

    private bool transferStarted;

    private long settleTick;

    private long nextShortcutTick;

    private int shortcutAttempts;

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
      this.tpAndChangeWorld = pi.GetIpcSubscriber<string, bool, string?, bool, int?, bool?, bool?, object>("Lifestream.TPAndChangeWorld");
      this.isBusy = pi.GetIpcSubscriber<bool>("Lifestream.IsBusy");

      this.plugin.Framework.Update += this.OnFrameworkUpdate;
    }

    /// <summary>
    /// Starts a trip to a world's market board.
    /// </summary>
    /// <param name="worldName">The world to go to.</param>
    /// <returns>True when a trip was handed to Lifestream, false when the world cannot be reached.</returns>
    public bool TravelToMarketBoard(string worldName)
    {
      this.ClearPending();

      var route = this.PickRoute(worldName, out var home, out var target);

      this.plugin.Log.Debug($"Market board travel to \"{worldName}\" goes by {route}");

      if (route == TravelRoute.Unreachable)
      {
        this.plugin.ChatGui.PrintError($"MarketTerror: cannot travel to {worldName}: {home?.Name} is in {home?.Region}, and characters from there cannot travel to {target?.Region}.");
        return false;
      }

      if (route == TravelRoute.DataCentreTransfer && this.TryStartTransfer(worldName))
      {
        return true;
      }

      this.plugin.CommandManager.ProcessCommand($"/li {worldName} mb");
      return true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
      this.plugin.Framework.Update -= this.OnFrameworkUpdate;
    }

    private TravelRoute PickRoute(string worldName, out WorldEntry? home, out WorldEntry? target)
    {
      var catalogue = this.plugin.WorldCatalogue;
      var state = this.plugin.PlayerState;

      home = catalogue.Find(PlayerWorld.HomeName(state));
      target = catalogue.Find(worldName);
      var current = catalogue.Find(PlayerWorld.CurrentName(state));

      return TravelRoutes.Pick(this.LifestreamListsWorld(worldName), home?.Region ?? string.Empty, current?.Region ?? string.Empty, target?.Region ?? string.Empty);
    }

    /// <summary>
    /// Asks Lifestream whether its <c>/li</c> command can go to a world.
    /// </summary>
    /// <param name="worldName">The world.</param>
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

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A transfer Lifestream refuses falls back to the /li command")]
    private bool TryStartTransfer(string worldName)
    {
      try
      {
        // The same request /li <world> mb makes for a data centre visit: the Ul'dah gateway, and
        // Lifestream's own settings for the arrival hop, the notification and the return to the gateway.
        this.tpAndChangeWorld.InvokeAction(worldName, true, null, false, UldahGateway, null, null);
      }
      catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
      {
        this.plugin.Log.Warning($"Lifestream did not take the data centre transfer to {worldName}, falling back to /li: {ex.Message}");
        return false;
      }

      var now = Environment.TickCount64;
      this.pendingWorld = worldName;
      this.pendingContentId = this.plugin.PlayerState.ContentId;
      this.pendingDeadlineTick = now + ArrivalTimeoutMs;
      this.transferStartDeadlineTick = now + TransferStartMs;
      this.transferStarted = false;
      this.settleTick = 0;
      this.nextShortcutTick = 0;
      this.shortcutAttempts = 0;
      return true;
    }

    private void ClearPending()
    {
      this.pendingWorld = string.Empty;
      this.pendingContentId = 0;
    }

    /// <summary>
    /// Sends the market board leg of a data centre transfer once the character stands on the target world.
    /// </summary>
    /// <param name="framework">The framework.</param>
    private void OnFrameworkUpdate(IFramework framework)
    {
      if (this.pendingWorld.Length == 0)
      {
        return;
      }

      var now = Environment.TickCount64;

      if (now > this.pendingDeadlineTick)
      {
        this.plugin.Log.Warning($"Gave up on the market board on {this.pendingWorld}: the character never arrived there");
        this.ClearPending();
        return;
      }

      var busy = this.LifestreamBusy();
      this.transferStarted |= busy;

      if (!this.transferStarted && now > this.transferStartDeadlineTick)
      {
        this.plugin.Log.Warning($"Lifestream never started the data centre transfer to {this.pendingWorld}");
        this.ClearPending();
        return;
      }

      var state = this.plugin.PlayerState;

      // The transfer logs the character out and back in, which keeps its content id; another one means
      // somebody else logged in and the trip is over.
      if (state.IsLoaded && state.ContentId != 0 && this.pendingContentId != 0 && state.ContentId != this.pendingContentId)
      {
        this.plugin.Log.Debug($"Dropped the market board leg to {this.pendingWorld}: a different character logged in");
        this.ClearPending();
        return;
      }

      if (this.plugin.GameGui.GetAddonByName("ItemSearch") != nint.Zero)
      {
        this.ClearPending();
        return;
      }

      var player = this.plugin.ObjectTable.LocalPlayer;
      var arrived = this.plugin.ClientState.IsLoggedIn
        && player is { IsTargetable: true }
        && string.Equals(PlayerWorld.CurrentName(state), this.pendingWorld, StringComparison.OrdinalIgnoreCase)
        && !busy;

      if (!arrived)
      {
        this.settleTick = 0;
        return;
      }

      if (this.settleTick == 0)
      {
        this.settleTick = now + ArrivalSettleMs;
        return;
      }

      if (now < this.settleTick || now < this.nextShortcutTick)
      {
        return;
      }

      if (this.shortcutAttempts >= MaxShortcutAttempts)
      {
        this.plugin.Log.Warning($"Gave up on the market board on {this.pendingWorld}: /li mb never opened it");
        this.ClearPending();
        return;
      }

      this.shortcutAttempts++;
      this.nextShortcutTick = now + ShortcutRetryMs;
      this.plugin.Log.Debug($"Arrived on {this.pendingWorld}; walking to the market board (attempt {this.shortcutAttempts})");
      this.plugin.CommandManager.ProcessCommand("/li mb");
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Must never throw into the framework update loop")]
    private bool LifestreamBusy()
    {
      try
      {
        return this.isBusy.InvokeFunc();
      }
      catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
      {
        return false;
      }
    }
  }
}
