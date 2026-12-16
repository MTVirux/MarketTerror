// <copyright file="LifestreamTravel.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Helpers
{
  using System;
  using System.Diagnostics.CodeAnalysis;
  using System.Linq;
  using Dalamud.Game.Chat;
  using Dalamud.Game.Text.SeStringHandling;
  using Dalamud.Plugin.Ipc;
  using Dalamud.Plugin.Services;
  using FFXIVClientStructs.FFXIV.Component.GUI;
  using Lumina.Excel.Sheets;

  /// <summary>
  /// Sends the character to a world's market board through Lifestream's <c>/li &lt;world&gt; mb</c>, and calls
  /// the trip off when the game turns it away because that world is congested.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Lifestream only goes to the worlds its own lists hold, and a name it does not hold falls through to its
  /// aethernet-shard search, which answers "Destination could not be found" without saying why. So those
  /// lists are asked first, through the IPC Lifestream reads them with, and a trip it would refuse is
  /// explained in chat instead of sent.
  /// </para>
  /// <para>
  /// A World Visit the game turns away for congestion is tried again by Lifestream every half minute or so,
  /// for as long as it takes, so a trip that is turned away is stopped through Lifestream's IPC and
  /// reported through <see cref="WorldCongested"/>, and anything waiting for the trip to arrive is let go.
  /// </para>
  /// </remarks>
  public sealed class LifestreamTravel : IDisposable
  {
    /// <summary>
    /// The game's World Visit window, which a trip that is turned away can leave open.
    /// </summary>
    private const string TravelWindowName = "WorldTravelSelect";

    private readonly MarketTerrorPlugin plugin;

    private readonly ICallGateSubscriber<string, bool> canVisitSameDc;

    private readonly ICallGateSubscriber<string, bool> canVisitCrossDc;

    private readonly ICallGateSubscriber<bool> isBusy;

    private readonly ICallGateSubscriber<object?> abort;

    /// <summary>
    /// The trip MarketTerror handed to Lifestream that Lifestream is still busy with, or null.
    /// </summary>
    private MarketBoardTrip? trip;

    /// <summary>
    /// The congestion messages in the client's language, put through <see cref="WorldCongestion.Normalise"/>,
    /// read the first time an error toast comes up during a trip.
    /// </summary>
    private string[]? congestionTexts;

    private bool isDisposed;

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
      this.isBusy = pi.GetIpcSubscriber<bool>("Lifestream.IsBusy");
      this.abort = pi.GetIpcSubscriber<object?>("Lifestream.Abort");

      this.plugin.Framework.Update += this.OnFrameworkUpdate;
      this.plugin.ChatGui.LogMessage += this.OnLogMessage;
      this.plugin.ToastGui.ErrorToast += this.OnErrorToast;
    }

    /// <summary>
    /// Raised with the world's name once a trip the game turned away because that world is congested has
    /// been called off, before anything waiting for the trip to arrive is let go.
    /// </summary>
    internal event Action<string>? WorldCongested;

    /// <summary>
    /// Gets the world a trip is being called off to because it is congested, or an empty string when none is.
    /// </summary>
    public string CallingOffWorld => this.trip is { IsCongested: true } congested ? congested.World : string.Empty;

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
        // Lifestream turns a trip down while it is busy with another, so only a trip it takes on is
        // followed, and one of MarketTerror's that is still going is not mistaken for this one.
        var busy = this.LifestreamBusy();

        this.plugin.CommandManager.ProcessCommand($"/li {worldName} mb");

        // Named as the caller named it, which is how the caller knows the world again when it is congested.
        if (!busy)
        {
          this.trip = new MarketBoardTrip(worldName, Environment.TickCount64);
        }

        return true;
      }

      var reason = TravelRoutes.Refusal(route, worldName, home, target, this.plugin.LifestreamVersion);

      this.plugin.Log.Information($"Did not send /li {worldName} mb: {reason}");
      this.plugin.ChatGui.PrintError($"MarketTerror: cannot travel to {worldName}. {reason}");
      return false;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
      if (this.isDisposed)
      {
        return;
      }

      this.plugin.Framework.Update -= this.OnFrameworkUpdate;
      this.plugin.ChatGui.LogMessage -= this.OnLogMessage;
      this.plugin.ToastGui.ErrorToast -= this.OnErrorToast;
      this.trip = null;
      this.WorldCongested = null;
      this.isDisposed = true;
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

    /// <summary>
    /// Asks Lifestream whether it is busy.
    /// </summary>
    /// <returns>True while Lifestream has a task going, false when it has none or cannot be asked.</returns>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A Lifestream that cannot be asked has nothing going that a trip could wait on")]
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

    /// <summary>
    /// Stops whatever Lifestream is doing, through its IPC, or through <c>/li stop</c> when the IPC is not there.
    /// </summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A Lifestream whose IPC cannot be reached still takes its own stop command")]
    private void StopLifestream()
    {
      try
      {
        this.abort.InvokeAction();
      }
      catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
      {
        this.plugin.Log.Warning($"Could not stop Lifestream through its IPC ({ex.Message}); sending /li stop instead");
        this.plugin.CommandManager.ProcessCommand("/li stop");
      }
    }

    /// <summary>
    /// Follows the trip that is going: lets it go once Lifestream is done with it, and calls it off when the
    /// game has turned it away because its world is congested.
    /// </summary>
    /// <param name="framework">The framework.</param>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Must never throw into the framework update loop")]
    private void OnFrameworkUpdate(IFramework framework)
    {
      var trip = this.trip;

      if (trip == null)
      {
        return;
      }

      try
      {
        // The World Visit window only matters once the trip is being called off.
        var step = trip.Next(Environment.TickCount64, this.LifestreamBusy(), trip.IsCongested && this.IsTravelWindowOpen());

        switch (step)
        {
          case TripStep.Ended:
            this.trip = null;
            break;

          case TripStep.StopLifestream:
            this.plugin.Log.Information($"The game turned the trip to {trip.World} away for congestion; stopping Lifestream, which would try it again for ever: {trip.CongestionMessage}");
            this.StopLifestream();
            break;

          case TripStep.CloseTravelWindow:
            this.CloseTravelWindow();
            break;

          case TripStep.CalledOff:
            this.FinishCallingOff(trip);
            break;
        }
      }
      catch (Exception ex)
      {
        this.plugin.Log.Error(ex, $"Following the trip to {trip.World} failed; no longer following it");

        if (ReferenceEquals(this.trip, trip))
        {
          this.trip = null;
        }
      }
    }

    /// <summary>
    /// Says a trip to a congested world was called off, and lets go of whatever was waiting for it to arrive.
    /// </summary>
    /// <param name="trip">The trip that was called off.</param>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A listener that throws must not keep the auto-search waiting on a trip that is over")]
    private void FinishCallingOff(MarketBoardTrip trip)
    {
      // Cleared first: a listener can start the next trip straight away.
      this.trip = null;

      if (trip.CallOffTimedOut)
      {
        this.plugin.Log.Warning($"Lifestream had not finished with the trip to {trip.World} {MarketBoardTrip.CallOffTimeoutMs / 1000}s after being told to stop; moving on anyway");
      }

      this.plugin.ChatGui.PrintError($"MarketTerror: stopped travelling to {trip.World}, which is congested. The game said: {trip.CongestionMessage}");

      try
      {
        this.WorldCongested?.Invoke(trip.World);
      }
      catch (Exception ex)
      {
        this.plugin.Log.Error(ex, $"A listener threw while being told {trip.World} is congested.");
      }

      this.plugin.AutoSearch.CallOffTravel($"{trip.World} is congested");
    }

    /// <summary>
    /// Notes the game turning the trip away, when the message is one that says its world is congested.
    /// </summary>
    /// <param name="message">The message, which is only valid until this returns.</param>
    private void OnLogMessage(ILogMessage message)
    {
      if (this.trip is not { IsCongested: false } || !WorldCongestion.IsCongestion(message.LogMessageId))
      {
        return;
      }

      this.NoteCongestion(this.MessageText(message.LogMessageId), $"log message {message.LogMessageId}");
    }

    /// <summary>
    /// Notes the game turning the trip away, when an error toast says its world is congested.
    /// </summary>
    /// <param name="message">The text of the toast.</param>
    /// <param name="isHandled">Whether the toast has been handled, which is left as it is.</param>
    /// <remarks>
    /// The game shows the congestion messages as an error toast too, which is heard as well in case one
    /// only ever comes up as a toast.
    /// </remarks>
    private void OnErrorToast(ref SeString message, ref bool isHandled)
    {
      if (this.trip is not { IsCongested: false })
      {
        return;
      }

      var text = message.TextValue;

      if (WorldCongestion.IsCongestion(text, this.CongestionTexts()))
      {
        this.NoteCongestion(text.Trim(), "error toast");
      }
    }

    /// <summary>
    /// Notes the game turning the trip that is going away because its world is congested.
    /// </summary>
    /// <param name="message">What the game said.</param>
    /// <param name="heardFrom">Where it was heard, for the log.</param>
    private void NoteCongestion(string message, string heardFrom)
    {
      var trip = this.trip;

      if (trip != null && trip.NoteCongestion(message))
      {
        this.plugin.Log.Debug($"Heard {trip.World} is congested from the game's {heardFrom}");
      }
    }

    /// <summary>
    /// Reads the congestion messages, in the client's language, the first time they are needed.
    /// </summary>
    /// <returns>The messages, put through <see cref="WorldCongestion.Normalise"/>.</returns>
    private string[] CongestionTexts()
    {
      return this.congestionTexts ??= WorldCongestion.MessageIds
        .Select(id => WorldCongestion.Normalise(this.MessageText(id)))
        .Where(text => text.Length > 0)
        .ToArray();
    }

    /// <summary>
    /// Reads a row of the game's LogMessage sheet, in the client's language.
    /// </summary>
    /// <param name="id">The row id.</param>
    /// <returns>The row's text, or an empty string when the sheet has no such row.</returns>
    private string MessageText(uint id)
    {
      var row = this.plugin.DataManager.GetExcelSheet<LogMessage>().GetRowOrDefault(id);

      return row?.Text.ExtractText().Trim() ?? string.Empty;
    }

    private unsafe bool IsTravelWindowOpen()
    {
      nint addon = this.plugin.GameGui.GetAddonByName(TravelWindowName);

      return addon != nint.Zero && ((AtkUnitBase*)addon)->IsVisible;
    }

    /// <summary>
    /// Closes the World Visit window a trip that was turned away left open, as Lifestream would have.
    /// </summary>
    private unsafe void CloseTravelWindow()
    {
      nint addon = this.plugin.GameGui.GetAddonByName(TravelWindowName);

      if (addon != nint.Zero)
      {
        this.plugin.Log.Debug("Closing the World Visit window the congested trip left open");
        ((AtkUnitBase*)addon)->Close(true);
      }
    }
  }
}
