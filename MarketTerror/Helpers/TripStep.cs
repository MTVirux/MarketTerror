// <copyright file="TripStep.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Helpers
{
  /// <summary>
  /// What a trip to another world's market board has to do next, as <see cref="MarketBoardTrip.Next"/> works it out.
  /// </summary>
  internal enum TripStep
  {
    /// <summary>Nothing yet: the trip is on its way, or Lifestream has still to let go of one being called off.</summary>
    Wait,

    /// <summary>Lifestream has finished, so the trip is over, wherever it got to.</summary>
    Ended,

    /// <summary>The destination is congested: stop Lifestream, which would otherwise try it again for ever.</summary>
    StopLifestream,

    /// <summary>Lifestream has stopped, but the World Visit window it had open is still up: close it.</summary>
    CloseTravelWindow,

    /// <summary>The trip to the congested world is wound down, so whoever was waiting on it can move on.</summary>
    CalledOff,
  }
}
