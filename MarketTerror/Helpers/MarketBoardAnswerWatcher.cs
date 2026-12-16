// <copyright file="MarketBoardAnswerWatcher.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Helpers
{
  using System;
  using System.Diagnostics.CodeAnalysis;
  using Dalamud.Hooking;
  using Dalamud.Plugin.Services;
  using FFXIVClientStructs.FFXIV.Client.Network;

  /// <summary>
  /// Tells the <see cref="MarketBoardThrottle"/> how the server answers every Market Board listings request.
  /// </summary>
  /// <remarks>
  /// The server answers a listings request with a packet that opens with a status, zero when the
  /// listings follow and anything else when the request was turned away, which is what the board shows
  /// as "Please wait and try again". Dalamud reads the same packet but keeps it to itself, so the handler
  /// is watched here. The packet is only read, and always handed on to the game untouched.
  /// </remarks>
  public sealed class MarketBoardAnswerWatcher : IDisposable
  {
    private readonly MarketBoardThrottle throttle;
    private readonly IPluginLog log;
    private readonly Hook<PacketDispatcher.Delegates.HandleMarketBoardItemRequestStartPacket>? hook;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarketBoardAnswerWatcher"/> class.
    /// </summary>
    /// <param name="interop">The game interop provider.</param>
    /// <param name="log">The plugin log.</param>
    /// <param name="throttle">The throttle the answers are noted on.</param>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Without the hook the throttle only paces requests, which must not stop the plugin from loading")]
    public MarketBoardAnswerWatcher(IGameInteropProvider interop, IPluginLog log, MarketBoardThrottle throttle)
    {
      ArgumentNullException.ThrowIfNull(interop);
      this.log = log ?? throw new ArgumentNullException(nameof(log));
      this.throttle = throttle ?? throw new ArgumentNullException(nameof(throttle));

      try
      {
        var address = PacketDispatcher.Addresses.HandleMarketBoardItemRequestStartPacket.Value;

        if (address == 0)
        {
          this.log.Warning("The Market Board answer handler was not found; requests are paced but refusals cannot be told apart from slow answers");
          return;
        }

        this.hook = interop.HookFromAddress<PacketDispatcher.Delegates.HandleMarketBoardItemRequestStartPacket>(address, this.OnRequestAnswered);
        this.hook.Enable();
        this.throttle.IsWatchingAnswers = true;
      }
      catch (Exception ex)
      {
        this.log.Warning(ex, "Could not watch the Market Board's answers; requests are paced but refusals cannot be told apart from slow answers");
        this.hook?.Dispose();
        this.hook = null;
      }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
      this.throttle.IsWatchingAnswers = false;
      this.hook?.Dispose();
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Must never throw into the game's packet handling")]
    private unsafe void OnRequestAnswered(uint targetId, nint packet)
    {
      uint? status = null;

      try
      {
        if (packet != nint.Zero)
        {
          status = *(uint*)packet;
        }
      }
      catch (Exception ex)
      {
        this.log.Error(ex, "Could not read a Market Board answer");
      }

      this.hook!.Original(targetId, packet);

      if (status == null)
      {
        return;
      }

      try
      {
        this.throttle.NoteAnswer(status == 0, Environment.TickCount64);

        if (status != 0)
        {
          var refusals = this.throttle.Refusals;
          var wait = Math.Max(0, this.throttle.NextRequestTick - Environment.TickCount64) / 1000.0;
          this.log.Debug($"The Market Board refused a listings request (status 0x{status:X}), {refusals} in a row; the next request waits {wait:F1}s");
        }
      }
      catch (Exception ex)
      {
        this.log.Error(ex, "Could not note a Market Board answer");
      }
    }
  }
}
