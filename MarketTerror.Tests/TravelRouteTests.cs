using MarketTerror.Helpers;
using MarketTerror.Services;
using Xunit;

namespace MarketTerror.Tests;

public class TravelRouteTests
{
  private const string JP = WorldRegions.Japan;
  private const string NA = WorldRegions.NorthAmerica;
  private const string EU = WorldRegions.Europe;
  private const string OCE = WorldRegions.Oceania;

  [Theory]
  [InlineData(EU, NA)]
  [InlineData(NA, EU)]
  [InlineData(EU, EU)]
  [InlineData(EU, OCE)]
  [InlineData(JP, OCE)]
  [InlineData(JP, NA)]
  [InlineData("", NA)]
  [InlineData(EU, "")]
  public void AWorldLifestreamListsKeepsTheCommand(string home, string target)
  {
    Assert.Equal(TravelRoute.Command, TravelRoutes.Pick(true, home, target));
  }

  [Theory]
  [InlineData(EU, NA)]
  [InlineData(JP, NA)]
  [InlineData("", "")]
  public void ALifestreamThatCannotBeAskedKeepsTheCommand(string home, string target)
  {
    Assert.Equal(TravelRoute.Command, TravelRoutes.Pick(null, home, target));
  }

  [Theory]
  [InlineData(EU, NA)]
  [InlineData(NA, EU)]
  public void ANorthAmericaEuropeTripLifestreamDoesNotListNeedsANewerLifestream(string home, string target)
  {
    Assert.Equal(TravelRoute.NeedsNewerLifestream, TravelRoutes.Pick(false, home, target));
  }

  [Theory]
  [InlineData(EU, JP)]
  [InlineData(NA, JP)]
  [InlineData(JP, NA)]
  [InlineData(JP, EU)]
  [InlineData(OCE, NA)]
  [InlineData(OCE, EU)]
  [InlineData(OCE, JP)]
  public void AWorldInARegionTheHomeCannotReachIsUnreachable(string home, string target)
  {
    Assert.Equal(TravelRoute.Unreachable, TravelRoutes.Pick(false, home, target));
  }

  [Theory]
  [InlineData(EU, EU)]
  [InlineData(NA, OCE)]
  [InlineData(JP, OCE)]
  [InlineData(OCE, OCE)]
  [InlineData("", NA)]
  [InlineData(EU, "")]
  public void AWorldEveryLifestreamListsOrAnUnknownRegionIsNotListed(string home, string target)
  {
    Assert.Equal(TravelRoute.NotListed, TravelRoutes.Pick(false, home, target));
  }

  [Fact]
  public void AnUnreachableWorldNamesBothRegions()
  {
    var home = new WorldEntry("Spriggan", "Chaos", EU);
    var target = new WorldEntry("Tonberry", "Elemental", JP);

    var reason = TravelRoutes.Refusal(TravelRoute.Unreachable, "Tonberry", home, target, new Version(2, 6, 2, 0));

    Assert.Equal("Spriggan is in Europe, and characters from there cannot travel to Japan.", reason);
  }

  [Fact]
  public void AnOldLifestreamIsAskedToBeUpdated()
  {
    var home = new WorldEntry("Spriggan", "Chaos", EU);
    var target = new WorldEntry("Jenova", "Aether", NA);

    var reason = TravelRoutes.Refusal(TravelRoute.NeedsNewerLifestream, "Jenova", home, target, new Version(2, 6, 0, 13));

    Assert.Equal(
      "Lifestream 2.6.0.13 has no route from Europe to Aether in North-America. "
        + "Update Lifestream: travel between North America and Europe needs 2.6.1.10 or later.",
      reason);
  }

  [Fact]
  public void AnUnknownLifestreamVersionIsLeftOut()
  {
    var home = new WorldEntry("Spriggan", "Chaos", EU);
    var target = new WorldEntry("Jenova", "Aether", NA);

    var reason = TravelRoutes.Refusal(TravelRoute.NeedsNewerLifestream, "Jenova", home, target, null);

    Assert.StartsWith("Lifestream has no route from Europe", reason);
  }

  [Fact]
  public void AWorldLifestreamDoesNotListIsNamed()
  {
    var reason = TravelRoutes.Refusal(TravelRoute.NotListed, "Jenova", null, null, null);

    Assert.Equal("Lifestream does not list Jenova among the worlds it can travel to right now.", reason);
  }
}
