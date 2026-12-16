using MarketTerror.Helpers;
using MarketTerror.Services;
using Xunit;

namespace MarketTerror.Tests;

public class MarketTargetsTests
{
  private const string NA = WorldRegions.NorthAmerica;
  private const string EU = WorldRegions.Europe;
  private const string OCE = WorldRegions.Oceania;

  private static readonly WorldEntry Spriggan = new("Spriggan", "Chaos", EU);

  private static readonly WorldEntry Jenova = new("Jenova", "Aether", NA);

  private static readonly WorldEntry Bismarck = new("Bismarck", "Materia", OCE);

  [Fact]
  public void TheRegionsAnEuropeanAndANorthAmericanCharacterReachAreTheSameMarkets()
  {
    Assert.True(MarketTargets.SameMarkets(WorldRegions.Reach(EU), WorldRegions.Reach(NA)));
  }

  [Fact]
  public void ADataCentreIsNotTheRegionsItSitsIn()
  {
    Assert.False(MarketTargets.SameMarkets(new[] { "Chaos" }, WorldRegions.Reach(EU)));
  }

  [Fact]
  public void ARegionOnItsOwnIsNotTheRegionsItCanTravelTo()
  {
    Assert.False(MarketTargets.SameMarkets(new[] { EU }, WorldRegions.Reach(EU)));
  }

  [Fact]
  public void NamesAreComparedWithoutCase()
  {
    Assert.True(MarketTargets.SameMarkets(new[] { "chaos" }, new[] { "Chaos" }));
  }

  [Fact]
  public void NothingIsNeverTheSameMarket()
  {
    Assert.False(MarketTargets.SameMarkets(Array.Empty<string>(), Array.Empty<string>()));
  }

  [Fact]
  public void EveryRegionAEuropeanCharacterReachesHasItsWorldsListingsComeBack()
  {
    var reach = WorldRegions.Reach(EU);

    Assert.True(MarketTargets.Reaches(reach, Spriggan));
    Assert.True(MarketTargets.Reaches(reach, Jenova));
    Assert.True(MarketTargets.Reaches(reach, Bismarck));
  }

  [Fact]
  public void ADataCentreOnlyReachesItsOwnWorlds()
  {
    var chaos = new[] { "Chaos" };

    Assert.True(MarketTargets.Reaches(chaos, Spriggan));
    Assert.False(MarketTargets.Reaches(chaos, Jenova));
    Assert.False(MarketTargets.Reaches(chaos, Bismarck));
  }

  [Fact]
  public void AWorldOnlyReachesItself()
  {
    Assert.True(MarketTargets.Reaches(new[] { "Spriggan" }, Spriggan));
    Assert.False(MarketTargets.Reaches(new[] { "Spriggan" }, Jenova));
  }
}
