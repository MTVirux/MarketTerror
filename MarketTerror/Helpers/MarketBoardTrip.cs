// <copyright file="MarketBoardTrip.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Helpers
{
  using System;

  /// <summary>
  /// One trip to another world's market board that MarketTerror handed to Lifestream, followed until
  /// Lifestream is done with it, so the trip can be called off when the game turns it away.
  /// </summary>
  /// <remarks>
  /// A World Visit the game turns away for congestion is tried again by Lifestream every half minute or
  /// so, for as long as it takes, and everything waiting on the trip waits with it. Only the game saying
  /// the destination is congested calls a trip off: anything else is left to Lifestream.
  /// </remarks>
  internal sealed class MarketBoardTrip
  {
    /// <summary>
    /// How long Lifestream is given to take the trip on before it being idle is read as the trip being over.
    /// </summary>
    public const long StartGraceMs = 500;

    /// <summary>
    /// How long a trip that is being called off waits for Lifestream to stop, and for the World Visit
    /// window to close, before whoever was waiting on it is let go anyway.
    /// </summary>
    public const long CallOffTimeoutMs = 10000;

    /// <summary>
    /// How long to give the World Visit window to close before asking it to close again.
    /// </summary>
    public const long CloseRetryMs = 500;

    private readonly long startTick;

    private long? callOffTick;

    private long? closeTick;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarketBoardTrip"/> class.
    /// </summary>
    /// <param name="world">The world the trip is going to.</param>
    /// <param name="startTick">When the trip was handed to Lifestream.</param>
    public MarketBoardTrip(string world, long startTick)
    {
      this.World = world ?? throw new ArgumentNullException(nameof(world));
      this.startTick = startTick;
    }

    /// <summary>Gets the world the trip is going to.</summary>
    public string World { get; }

    /// <summary>
    /// Gets what the game said when it turned the trip away for congestion, or an empty string while it has not.
    /// </summary>
    public string CongestionMessage { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether the game has turned the trip away because its world is congested.</summary>
    public bool IsCongested => this.CongestionMessage.Length > 0;

    /// <summary>Gets a value indicating whether Lifestream has been told to stop the trip.</summary>
    public bool IsCallingOff => this.callOffTick.HasValue;

    /// <summary>
    /// Gets a value indicating whether the trip was let go of before Lifestream stopped, or before the World
    /// Visit window closed, which is only known once <see cref="Next"/> has said <see cref="TripStep.CalledOff"/>.
    /// </summary>
    public bool CallOffTimedOut { get; private set; }

    /// <summary>
    /// Notes the game turning the trip away because its world is congested.
    /// </summary>
    /// <param name="message">What the game said.</param>
    /// <returns>True the first time, false when the trip already knew.</returns>
    public bool NoteCongestion(string message)
    {
      ArgumentNullException.ThrowIfNull(message);

      if (this.IsCongested)
      {
        return false;
      }

      // An empty message would read as the trip not being congested at all.
      this.CongestionMessage = message.Length > 0 ? message : this.World;
      return true;
    }

    /// <summary>
    /// Works out what the trip has to do next.
    /// </summary>
    /// <param name="now">The current tick count.</param>
    /// <param name="lifestreamBusy">Whether Lifestream is busy, false when it cannot be asked.</param>
    /// <param name="travelWindowOpen">Whether the game's World Visit window is open.</param>
    /// <returns>The step to take. <see cref="TripStep.Ended"/> and <see cref="TripStep.CalledOff"/> are the last.</returns>
    public TripStep Next(long now, bool lifestreamBusy, bool travelWindowOpen)
    {
      if (!this.IsCongested)
      {
        return now - this.startTick >= StartGraceMs && !lifestreamBusy ? TripStep.Ended : TripStep.Wait;
      }

      if (!this.callOffTick.HasValue)
      {
        this.callOffTick = now;
        return TripStep.StopLifestream;
      }

      var timedOut = now - this.callOffTick.Value >= CallOffTimeoutMs;

      // Lifestream drains its tasks after being told to stop, and turns down a new trip until it has.
      if (lifestreamBusy && !timedOut)
      {
        return TripStep.Wait;
      }

      if (travelWindowOpen && !timedOut)
      {
        if (this.closeTick.HasValue && now - this.closeTick.Value < CloseRetryMs)
        {
          return TripStep.Wait;
        }

        this.closeTick = now;
        return TripStep.CloseTravelWindow;
      }

      this.CallOffTimedOut = lifestreamBusy || travelWindowOpen;
      return TripStep.CalledOff;
    }
  }
}
