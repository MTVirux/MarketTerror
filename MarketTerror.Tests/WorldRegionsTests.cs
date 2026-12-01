using MarketTerror.Helpers;
using Xunit;

namespace MarketTerror.Tests;

public class WorldRegionsTests
{
  private const string JP = WorldRegions.Japan;
  private const string NA = WorldRegions.NorthAmerica;
  private const string EU = WorldRegions.Europe;
  private const string OCE = WorldRegions.Oceania;
  private const string CN = WorldRegions.China;

  [Theory]
  [InlineData(JP, JP, true)]
  [InlineData(JP, NA, false)]
  [InlineData(JP, EU, false)]
  [InlineData(JP, OCE, true)]
  [InlineData(JP, CN, false)]
  [InlineData(NA, JP, false)]
  [InlineData(NA, NA, true)]
  [InlineData(NA, EU, true)]
  [InlineData(NA, OCE, true)]
  [InlineData(NA, CN, false)]
  [InlineData(EU, JP, false)]
  [InlineData(EU, NA, true)]
  [InlineData(EU, EU, true)]
  [InlineData(EU, OCE, true)]
  [InlineData(EU, CN, false)]
  [InlineData(OCE, JP, false)]
  [InlineData(OCE, NA, false)]
  [InlineData(OCE, EU, false)]
  [InlineData(OCE, OCE, true)]
  [InlineData(OCE, CN, false)]
  [InlineData(CN, JP, false)]
  [InlineData(CN, NA, false)]
  [InlineData(CN, EU, false)]
  [InlineData(CN, OCE, false)]
  [InlineData(CN, CN, true)]
  public void CanTravelMatchesTheMatrix(string home, string target, bool expected)
  {
    Assert.Equal(expected, WorldRegions.CanTravel(home, target));
  }

  [Theory]
  [InlineData("", NA)]
  [InlineData(NA, "")]
  [InlineData("", "")]
  [InlineData("Atlantis", OCE)]
  [InlineData(NA, "Atlantis")]
  [InlineData("north-america", EU)]
  public void CanTravelRejectsEmptyAndUnknownNames(string home, string target)
  {
    Assert.False(WorldRegions.CanTravel(home, target));
  }

  [Theory]
  [InlineData(NA, new[] { EU, OCE })]
  [InlineData(EU, new[] { NA, OCE })]
  [InlineData(JP, new[] { OCE })]
  [InlineData(OCE, new string[0])]
  [InlineData(CN, new string[0])]
  [InlineData("Atlantis", new string[0])]
  public void DestinationsListTheOtherRegions(string home, string[] expected)
  {
    Assert.Equal(expected, WorldRegions.Destinations(home));
  }

  [Theory]
  [InlineData(NA, new[] { NA, EU, OCE })]
  [InlineData(EU, new[] { EU, NA, OCE })]
  [InlineData(JP, new[] { JP, OCE })]
  [InlineData(OCE, new[] { OCE })]
  [InlineData(CN, new[] { CN })]
  public void ReachPutsTheHomeRegionFirst(string home, string[] expected)
  {
    Assert.Equal(expected, WorldRegions.Reach(home));
  }

  [Theory]
  [InlineData(1u, JP)]
  [InlineData(2u, NA)]
  [InlineData(3u, EU)]
  [InlineData(4u, OCE)]
  [InlineData(5u, CN)]
  [InlineData(0u, "")]
  [InlineData(99u, "")]
  public void GetNameResolvesRegionRows(uint rowId, string expected)
  {
    Assert.Equal(expected, WorldRegions.GetName(rowId));
  }

  [Theory]
  [InlineData(OCE, NA, NA)]
  [InlineData(OCE, JP, JP)]
  [InlineData(OCE, EU, EU)]
  [InlineData(NA, EU, NA)]
  [InlineData(EU, NA, EU)]
  [InlineData(JP, NA, JP)]
  [InlineData(NA, OCE, NA)]
  [InlineData(OCE, CN, OCE)]
  [InlineData(NA, "", NA)]
  [InlineData(OCE, "", OCE)]
  [InlineData(NA, NA, NA)]
  [InlineData(OCE, OCE, OCE)]
  public void ScopeRegionKeepsTheHomeRegionOnlyWhereThereIsNoWayBack(string world, string home, string expected)
  {
    Assert.Equal(expected, WorldRegions.ScopeRegion(world, home));
  }
}
