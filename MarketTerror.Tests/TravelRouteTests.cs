using MarketTerror.Helpers;
using Xunit;

namespace MarketTerror.Tests;

public class TravelRouteTests
{
  private const string JP = WorldRegions.Japan;
  private const string NA = WorldRegions.NorthAmerica;
  private const string EU = WorldRegions.Europe;
  private const string OCE = WorldRegions.Oceania;

  [Theory]
  [InlineData(EU, EU, NA)]
  [InlineData(NA, NA, EU)]
  [InlineData(EU, OCE, NA)]
  [InlineData(NA, OCE, EU)]
  public void AWorldLifestreamDoesNotListGoesAsADataCentreTransferWhenTheRegionIsReachable(string home, string current, string target)
  {
    Assert.Equal(TravelRoute.DataCentreTransfer, TravelRoutes.Pick(false, home, current, target));
  }

  [Theory]
  [InlineData(EU, EU, JP)]
  [InlineData(NA, NA, JP)]
  [InlineData(JP, JP, NA)]
  [InlineData(OCE, OCE, EU)]
  public void AWorldInARegionTheHomeCannotReachIsUnreachable(string home, string current, string target)
  {
    Assert.Equal(TravelRoute.Unreachable, TravelRoutes.Pick(false, home, current, target));
  }

  [Theory]
  [InlineData(EU, EU, NA)]
  [InlineData(EU, EU, EU)]
  [InlineData(EU, EU, OCE)]
  [InlineData(JP, JP, NA)]
  public void AWorldLifestreamListsKeepsTheCommand(string home, string current, string target)
  {
    Assert.Equal(TravelRoute.Command, TravelRoutes.Pick(true, home, current, target));
  }

  [Theory]
  [InlineData(EU, EU, NA)]
  [InlineData(JP, JP, NA)]
  public void ALifestreamThatCannotBeAskedKeepsTheCommand(string home, string current, string target)
  {
    Assert.Equal(TravelRoute.Command, TravelRoutes.Pick(null, home, current, target));
  }

  [Theory]
  [InlineData(EU, EU, EU)]
  [InlineData(NA, EU, EU)]
  [InlineData("", EU, NA)]
  [InlineData(EU, "", NA)]
  [InlineData(EU, EU, "")]
  public void ASameRegionTripOrAnUnknownRegionKeepsTheCommand(string home, string current, string target)
  {
    Assert.Equal(TravelRoute.Command, TravelRoutes.Pick(false, home, current, target));
  }
}
