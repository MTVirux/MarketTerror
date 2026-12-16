using MarketTerror.Helpers;
using Xunit;

namespace MarketTerror.Tests;

public class MarketBoardTripTests
{
  private const string World = "Gilgamesh";
  private const string Congestion = "This World is experiencing congestion. Character movement is limited at this time.";
  private const long Start = 1_000_000;

  [Fact]
  public void ATripLifestreamHasNotStartedYetIsNotOver()
  {
    var trip = new MarketBoardTrip(World, Start);

    Assert.Equal(TripStep.Wait, trip.Next(Start + 100, lifestreamBusy: false, travelWindowOpen: false));
  }

  [Fact]
  public void ATripEndsOnceLifestreamIsDone()
  {
    var trip = new MarketBoardTrip(World, Start);

    Assert.Equal(TripStep.Wait, trip.Next(Start + 1000, lifestreamBusy: true, travelWindowOpen: false));
    Assert.Equal(TripStep.Ended, trip.Next(Start + MarketBoardTrip.StartGraceMs, lifestreamBusy: false, travelWindowOpen: false));
  }

  [Fact]
  public void ATripIsFollowedForAsLongAsLifestreamIsBusy()
  {
    var trip = new MarketBoardTrip(World, Start);

    // A data centre visit keeps Lifestream busy through the lobby and any queue.
    Assert.Equal(TripStep.Wait, trip.Next(Start + 3_600_000, lifestreamBusy: true, travelWindowOpen: false));
    Assert.False(trip.IsCongested);
  }

  [Fact]
  public void ACongestedTripStopsLifestreamOnce()
  {
    var trip = new MarketBoardTrip(World, Start);

    Assert.True(trip.NoteCongestion(Congestion));
    Assert.Equal(TripStep.StopLifestream, trip.Next(Start + 50, lifestreamBusy: true, travelWindowOpen: true));
    Assert.True(trip.IsCallingOff);
    Assert.Equal(TripStep.Wait, trip.Next(Start + 100, lifestreamBusy: true, travelWindowOpen: true));
  }

  [Fact]
  public void ACongestedTripIsCalledOffWithoutWaitingForTheStartGrace()
  {
    var trip = new MarketBoardTrip(World, Start);

    trip.NoteCongestion(Congestion);

    Assert.Equal(TripStep.StopLifestream, trip.Next(Start, lifestreamBusy: false, travelWindowOpen: false));
    Assert.Equal(TripStep.CalledOff, trip.Next(Start + 1, lifestreamBusy: false, travelWindowOpen: false));
    Assert.False(trip.CallOffTimedOut);
  }

  [Fact]
  public void ACalledOffTripWaitsForLifestreamToLetGo()
  {
    var trip = new MarketBoardTrip(World, Start);

    trip.NoteCongestion(Congestion);
    trip.Next(Start + 1000, lifestreamBusy: true, travelWindowOpen: false);

    Assert.Equal(TripStep.Wait, trip.Next(Start + 1100, lifestreamBusy: true, travelWindowOpen: false));
    Assert.Equal(TripStep.CalledOff, trip.Next(Start + 1200, lifestreamBusy: false, travelWindowOpen: false));
    Assert.False(trip.CallOffTimedOut);
  }

  [Fact]
  public void ACalledOffTripClosesTheWorldVisitWindowItLeftOpen()
  {
    var trip = new MarketBoardTrip(World, Start);

    trip.NoteCongestion(Congestion);
    trip.Next(Start + 1000, lifestreamBusy: true, travelWindowOpen: true);

    Assert.Equal(TripStep.CloseTravelWindow, trip.Next(Start + 1100, lifestreamBusy: false, travelWindowOpen: true));

    // The window gets a moment to close before it is asked again.
    Assert.Equal(TripStep.Wait, trip.Next(Start + 1200, lifestreamBusy: false, travelWindowOpen: true));
    Assert.Equal(TripStep.CloseTravelWindow, trip.Next(Start + 1100 + MarketBoardTrip.CloseRetryMs, lifestreamBusy: false, travelWindowOpen: true));
    Assert.Equal(TripStep.CalledOff, trip.Next(Start + 2000, lifestreamBusy: false, travelWindowOpen: false));
  }

  [Fact]
  public void ACalledOffTripIsLetGoOfWhenLifestreamNeverStops()
  {
    var trip = new MarketBoardTrip(World, Start);

    trip.NoteCongestion(Congestion);
    trip.Next(Start, lifestreamBusy: true, travelWindowOpen: false);

    Assert.Equal(TripStep.Wait, trip.Next(Start + MarketBoardTrip.CallOffTimeoutMs - 1, lifestreamBusy: true, travelWindowOpen: false));
    Assert.Equal(TripStep.CalledOff, trip.Next(Start + MarketBoardTrip.CallOffTimeoutMs, lifestreamBusy: true, travelWindowOpen: false));
    Assert.True(trip.CallOffTimedOut);
  }

  [Fact]
  public void ACalledOffTripIsLetGoOfWhenTheWindowNeverCloses()
  {
    var trip = new MarketBoardTrip(World, Start);

    trip.NoteCongestion(Congestion);
    trip.Next(Start, lifestreamBusy: false, travelWindowOpen: true);

    Assert.Equal(TripStep.CalledOff, trip.Next(Start + MarketBoardTrip.CallOffTimeoutMs, lifestreamBusy: false, travelWindowOpen: true));
    Assert.True(trip.CallOffTimedOut);
  }

  [Fact]
  public void OnlyTheFirstCongestionMessageIsKept()
  {
    var trip = new MarketBoardTrip(World, Start);

    Assert.True(trip.NoteCongestion(Congestion));
    Assert.False(trip.NoteCongestion("Destination unavailable due to World congestion."));
    Assert.Equal(Congestion, trip.CongestionMessage);
  }

  [Fact]
  public void AnEmptyCongestionMessageStillCountsAsCongestion()
  {
    var trip = new MarketBoardTrip(World, Start);

    Assert.True(trip.NoteCongestion(string.Empty));
    Assert.True(trip.IsCongested);
  }
}
