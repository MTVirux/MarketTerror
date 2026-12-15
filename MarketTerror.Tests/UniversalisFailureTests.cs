using System.Net;
using System.Text.Json;
using MarketTerror.Helpers;
using Xunit;

namespace MarketTerror.Tests;

public class UniversalisFailureTests
{
  private static HttpRequestException Status(int status) =>
    new HttpRequestException("failed", null, status == 0 ? null : (HttpStatusCode)status);

  [Theory]
  [InlineData(0, true)]
  [InlineData(408, true)]
  [InlineData(429, true)]
  [InlineData(500, true)]
  [InlineData(502, true)]
  [InlineData(503, true)]
  [InlineData(504, true)]
  [InlineData(400, false)]
  [InlineData(403, false)]
  [InlineData(404, false)]
  public void OnlyRetriesWhatCanGoDifferentlyNextTime(int status, bool expected)
  {
    Assert.Equal(expected, UniversalisFailure.IsTransient(Status(status)));
  }

  [Fact]
  public void NamesAMissingItem()
  {
    var reason = UniversalisFailure.Describe(Status(404));

    Assert.Contains("HTTP 404", reason);
    Assert.Contains("not be sold on the Market Board", reason);
  }

  [Fact]
  public void NamesARateLimit()
  {
    Assert.Contains("rate limiting", UniversalisFailure.Describe(Status(429)));
  }

  [Fact]
  public void NamesAServerError()
  {
    Assert.Equal("Universalis is having trouble (HTTP 503)", UniversalisFailure.Describe(Status(503)));
  }

  [Fact]
  public void NamesARefusal()
  {
    Assert.Equal("Universalis refused the request (HTTP 400)", UniversalisFailure.Describe(Status(400)));
  }

  [Fact]
  public void NamesAnUnreachableServer()
  {
    Assert.Equal("Universalis could not be reached: failed", UniversalisFailure.Describe(Status(0)));
  }

  [Fact]
  public void NamesAnUnreadableAnswer()
  {
    Assert.Contains("could not read", UniversalisFailure.Describe(new JsonException("bad")));
  }

  [Fact]
  public void NamesATimeout()
  {
    var timeout = new TaskCanceledException("timed out", new TimeoutException());

    Assert.Equal(UniversalisFailure.TimedOut, UniversalisFailure.Describe(timeout));
  }
}
