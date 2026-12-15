// <copyright file="UniversalisFailure.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Helpers
{
  using System;
  using System.Net;
  using System.Net.Http;
  using System.Text.Json;

  /// <summary>
  /// Sorts out what a failed Universalis request means: whether it is worth making again, and how to
  /// tell the user about it.
  /// </summary>
  internal static class UniversalisFailure
  {
    /// <summary>
    /// What a request reads as when HttpClient gave up waiting on it.
    /// </summary>
    public const string TimedOut = "Universalis did not answer in time";

    /// <summary>
    /// Checks whether a failed request is worth making again.
    /// </summary>
    /// <param name="ex">What the request threw.</param>
    /// <returns>True when no answer came back at all, or the answer was a timeout, a rate limit or a server error.</returns>
    /// <remarks>
    /// Anything else is an answer that will not change on its own: a 404 for an item Universalis does
    /// not track stays a 404, and retrying it only holds the rest of a bulk job back.
    /// </remarks>
    public static bool IsTransient(HttpRequestException ex)
    {
      ArgumentNullException.ThrowIfNull(ex);

      return ex.StatusCode is null
        or HttpStatusCode.RequestTimeout
        or HttpStatusCode.TooManyRequests
        or >= HttpStatusCode.InternalServerError;
    }

    /// <summary>
    /// Puts a failed request into words the user can act on.
    /// </summary>
    /// <param name="ex">What the request threw.</param>
    /// <returns>The reason, without a full stop so it can be strung together with others.</returns>
    public static string Describe(Exception ex)
    {
      ArgumentNullException.ThrowIfNull(ex);

      return ex switch
      {
        HttpRequestException { StatusCode: HttpStatusCode.NotFound } =>
          "Universalis has no market data for it (HTTP 404); it may not be sold on the Market Board",
        HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } =>
          "Universalis is rate limiting requests (HTTP 429); try again in a moment",
        HttpRequestException { StatusCode: { } status } when status >= HttpStatusCode.InternalServerError =>
          FormattableString.Invariant($"Universalis is having trouble (HTTP {(int)status})"),
        HttpRequestException { StatusCode: { } status } =>
          FormattableString.Invariant($"Universalis refused the request (HTTP {(int)status})"),
        HttpRequestException http => $"Universalis could not be reached: {http.Message}",
        JsonException => "Universalis answered with data the plugin could not read",
        OperationCanceledException => TimedOut,
        _ => ex.Message,
      };
    }
  }
}
