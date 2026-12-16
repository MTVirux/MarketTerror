using MarketTerror.Helpers;
using Xunit;

namespace MarketTerror.Tests;

public class MarketBoardThrottleTests
{
  private const long Start = 1_000_000;

  [Fact]
  public void AFreshThrottleLetsTheFirstRequestThrough()
  {
    var throttle = new MarketBoardThrottle();

    Assert.True(throttle.CanRequest(Start));
    Assert.Equal(0, throttle.Refusals);
    Assert.Equal(MarketBoardThrottle.Never, throttle.LastRequestTick);
  }

  [Fact]
  public void RequestsAreSpacedByTheMinimumGap()
  {
    var throttle = new MarketBoardThrottle();

    throttle.NoteRequest(Start);

    Assert.False(throttle.CanRequest(Start + MarketBoardThrottle.MinGapMs - 1));
    Assert.True(throttle.CanRequest(Start + MarketBoardThrottle.MinGapMs));
  }

  [Fact]
  public void AnAnswerToSomeoneElsesRequestSpacesTheNextOneToo()
  {
    var throttle = new MarketBoardThrottle();

    throttle.NoteAnswer(accepted: true, Start);

    Assert.False(throttle.CanRequest(Start + 1));
    Assert.Equal(Start + MarketBoardThrottle.MinGapMs, throttle.NextRequestTick);
  }

  [Theory]
  [InlineData(0, 0)]
  [InlineData(1, 5000)]
  [InlineData(2, 10000)]
  [InlineData(3, 20000)]
  [InlineData(4, 40000)]
  [InlineData(5, 60000)]
  [InlineData(6, 60000)]
  [InlineData(1000, 60000)]
  public void BackoffDoublesUpToTheCap(int refusals, long expected)
  {
    Assert.Equal(expected, MarketBoardThrottle.BackoffMs(refusals));
  }

  [Fact]
  public void RefusalsInARowPushTheNextRequestFurtherBack()
  {
    var throttle = new MarketBoardThrottle();

    throttle.NoteRequest(Start);
    throttle.NoteAnswer(accepted: false, Start + 100);

    Assert.Equal(1, throttle.Refusals);
    Assert.Equal(Start + 100 + MarketBoardThrottle.FirstBackoffMs, throttle.NextRequestTick);

    var retry = throttle.NextRequestTick;
    throttle.NoteRequest(retry);
    throttle.NoteAnswer(accepted: false, retry + 100);

    Assert.Equal(2, throttle.Refusals);
    Assert.Equal(retry + 100 + (2 * MarketBoardThrottle.FirstBackoffMs), throttle.NextRequestTick);
  }

  [Fact]
  public void AnAcceptedAnswerPutsThePaceBackToNormal()
  {
    var throttle = new MarketBoardThrottle();

    throttle.NoteAnswer(accepted: false, Start);
    throttle.NoteAnswer(accepted: false, Start + 10_000);
    throttle.NoteAnswer(accepted: true, Start + 40_000);

    Assert.Equal(0, throttle.Refusals);
    Assert.Equal(Start + 40_000 + MarketBoardThrottle.MinGapMs, throttle.NextRequestTick);
  }

  [Fact]
  public void AnUnansweredRequestIsPacedLikeARefusal()
  {
    var throttle = new MarketBoardThrottle();

    throttle.NoteRequest(Start);
    throttle.NoteUnanswered(Start + 15_000);

    Assert.Equal(1, throttle.Refusals);
    Assert.False(throttle.CanRequest(Start + 15_000 + MarketBoardThrottle.FirstBackoffMs - 1));
    Assert.True(throttle.CanRequest(Start + 15_000 + MarketBoardThrottle.FirstBackoffMs));
  }

  [Fact]
  public void AnswerSinceOnlyLooksAtAnswersFromThatPointOn()
  {
    var throttle = new MarketBoardThrottle();

    throttle.NoteAnswer(accepted: false, Start);

    Assert.Equal(ListingsAnswer.Refused, throttle.AnswerSince(Start));
    Assert.Equal(ListingsAnswer.None, throttle.AnswerSince(Start + 1));

    throttle.NoteAnswer(accepted: true, Start + 5_000);

    Assert.Equal(ListingsAnswer.Accepted, throttle.AnswerSince(Start + 1));
  }

  [Fact]
  public void AnswerSinceGoesByTheLatestAnswer()
  {
    var throttle = new MarketBoardThrottle();

    throttle.NoteAnswer(accepted: true, Start);
    throttle.NoteAnswer(accepted: false, Start + 10);

    Assert.Equal(ListingsAnswer.Refused, throttle.AnswerSince(Start));
  }

  [Fact]
  public void OnlyAnAnswerThatCameThroughProvesTheBoardIsHeard()
  {
    var throttle = new MarketBoardThrottle { IsWatchingAnswers = true };

    Assert.False(throttle.HearsAnswers);

    throttle.NoteUnanswered(Start);
    Assert.False(throttle.HearsAnswers);

    throttle.NoteAnswer(accepted: true, Start + 10_000);
    Assert.True(throttle.HearsAnswers);

    throttle.IsWatchingAnswers = false;
    Assert.False(throttle.HearsAnswers);
  }
}
