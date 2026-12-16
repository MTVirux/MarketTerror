using MarketTerror.Helpers;
using Xunit;

namespace MarketTerror.Tests;

public class WorldCongestionTests
{
  // The congestion rows as the English, German, French and Japanese clients spell them.
  private const string English9427 = "This World is experiencing congestion. Character movement is limited at this time.";
  private const string German9427 = "Da diese Welt gerade ausgelastet ist, bestehen gewisse Ein­schrän­kungen beim Reisen.";
  private const string French9426 = "Ce Monde est ac­tu­el­le­ment encombré. Les voyages sont désactivés pour tous les personnages.";
  private const string Japanese9419 = "このワールドは現在混雑中のため、ホームワールドキャラクター以外の移動が制限されています。";

  [Theory]
  [InlineData(9419u)]
  [InlineData(9420u)]
  [InlineData(9426u)]
  [InlineData(9427u)]
  public void EveryWorldCongestionRowIsCongestion(uint id)
  {
    Assert.True(WorldCongestion.IsCongestion(id));
  }

  [Theory]
  [InlineData(0u)]
  [InlineData(3376u)] // The estate hall is congested: not a World Visit.
  [InlineData(9412u)] // World Visit canceled.
  [InlineData(9421u)] // World exists on the same data center.
  [InlineData(9424u)] // Movement restricted, but not for congestion.
  [InlineData(9425u)]
  [InlineData(10143u)] // The island sanctuary is congested: not a World Visit.
  public void OtherRowsAreNotCongestion(uint id)
  {
    Assert.False(WorldCongestion.IsCongestion(id));
  }

  [Fact]
  public void AToastMatchesItsRowWhateverTheSpacingAndCase()
  {
    var rows = new[] { WorldCongestion.Normalise(English9427) };

    Assert.True(WorldCongestion.IsCongestion(English9427, rows));
    Assert.True(WorldCongestion.IsCongestion("  this world is experiencing congestion.\nCharacter movement is limited at this time. ", rows));
  }

  [Theory]
  [InlineData(German9427, "Da diese Welt gerade ausgelastet ist, bestehen gewisse Einschränkungen beim Reisen.")]
  [InlineData(German9427, "Da diese Welt gerade ausgelastet ist, bestehen gewisse Ein-schrän-kungen beim Reisen.")]
  [InlineData(French9426, "Ce Monde est actuellement encombré. Les voyages sont désactivés pour tous les personnages.")]
  [InlineData(French9426, French9426)]
  public void SoftHyphensDoNotStopAToastMatching(string row, string toast)
  {
    Assert.True(WorldCongestion.IsCongestion(toast, new[] { WorldCongestion.Normalise(row) }));
  }

  [Fact]
  public void AJapaneseToastMatchesItsRow()
  {
    var rows = new[] { WorldCongestion.Normalise(Japanese9419) };

    Assert.True(WorldCongestion.IsCongestion(Japanese9419, rows));
  }

  [Theory]
  [InlineData("World Visit canceled.")]
  [InlineData("This World is experiencing congestion.")]
  [InlineData("")]
  [InlineData("   ")]
  public void OtherToastsAreNotCongestion(string toast)
  {
    var rows = new[] { WorldCongestion.Normalise(English9427), WorldCongestion.Normalise(French9426) };

    Assert.False(WorldCongestion.IsCongestion(toast, rows));
  }

  [Fact]
  public void NoRowsMatchNothing()
  {
    Assert.False(WorldCongestion.IsCongestion(English9427, System.Array.Empty<string>()));
  }
}
