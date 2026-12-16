// <copyright file="MarketBoardThrottle.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Helpers
{
  using System;

  /// <summary>
  /// How the Market Board answered the listings requests made since a point in time.
  /// </summary>
  public enum ListingsAnswer
  {
    /// <summary>No answer has come in since then.</summary>
    None,

    /// <summary>The latest answer let the request through, so its listings are on their way.</summary>
    Accepted,

    /// <summary>The latest answer refused the request: the board's "Please wait and try again".</summary>
    Refused,
  }

  /// <summary>
  /// Paces the listings requests Market Terror makes so they keep to the Market Board's throttle.
  /// </summary>
  /// <remarks>
  /// The server answers every listings request before it sends a single listing, and a request that
  /// comes too soon after the last one is answered with a refusal and nothing else. Every answer counts,
  /// whoever asked, so the game's own requests and the player's clicks space Market Terror's out too.
  /// A refusal pushes the next request back, twice as far for every refusal in a row, and the first
  /// answer that goes through puts the pace back to normal. Answers are noted wherever the game handles
  /// them and requests on the framework thread, so every member takes the same lock.
  /// </remarks>
  public sealed class MarketBoardThrottle
  {
    /// <summary>
    /// The least time left between one listings request and the next, or the answer to the last one.
    /// </summary>
    public const long MinGapMs = 2500;

    /// <summary>
    /// How long the first refusal in a row holds the next request back.
    /// </summary>
    public const long FirstBackoffMs = 5000;

    /// <summary>
    /// The longest a refusal holds the next request back, however many came before it.
    /// </summary>
    public const long MaxBackoffMs = 60000;

    /// <summary>
    /// Stands in for a tick nothing has happened at yet, far enough below any real tick that adding a
    /// gap to it cannot overflow or land in the present.
    /// </summary>
    public const long Never = long.MinValue / 4;

    private readonly object gate = new object();

    private long lastRequestTick = Never;
    private long lastAnswerTick = Never;
    private long lastRefusalTick = Never;
    private bool lastAnswerAccepted;
    private int refusals;
    private bool watchingAnswers;
    private bool heardAnswer;

    /// <summary>
    /// Gets or sets a value indicating whether something is set up to pass the board's answers to <see cref="NoteAnswer"/>.
    /// </summary>
    public bool IsWatchingAnswers
    {
      get
      {
        lock (this.gate)
        {
          return this.watchingAnswers;
        }
      }

      set
      {
        lock (this.gate)
        {
          this.watchingAnswers = value;
        }
      }
    }

    /// <summary>
    /// Gets a value indicating whether the board's answers are known to reach <see cref="NoteAnswer"/>,
    /// so a request that was never answered can be told apart from one that was. That takes an answer
    /// actually coming through, not only something watching for them.
    /// </summary>
    public bool HearsAnswers
    {
      get
      {
        lock (this.gate)
        {
          return this.watchingAnswers && this.heardAnswer;
        }
      }
    }

    /// <summary>
    /// Gets how many answers in a row have refused, or 0 when the latest one let its request through.
    /// </summary>
    public int Refusals
    {
      get
      {
        lock (this.gate)
        {
          return this.refusals;
        }
      }
    }

    /// <summary>
    /// Gets the tick Market Terror last asked the board for something at, or <see cref="Never"/> when it never has.
    /// </summary>
    public long LastRequestTick
    {
      get
      {
        lock (this.gate)
        {
          return this.lastRequestTick;
        }
      }
    }

    /// <summary>
    /// Gets the tick the next request may be made at.
    /// </summary>
    public long NextRequestTick
    {
      get
      {
        lock (this.gate)
        {
          var next = Math.Max(this.lastRequestTick, this.lastAnswerTick) + MinGapMs;

          if (this.refusals > 0)
          {
            next = Math.Max(next, this.lastRefusalTick + BackoffMs(this.refusals));
          }

          return next;
        }
      }
    }

    /// <summary>
    /// Works out how long a run of refusals holds the next request back.
    /// </summary>
    /// <param name="refusalsInARow">How many answers in a row have refused.</param>
    /// <returns>The wait after the latest refusal, in milliseconds.</returns>
    public static long BackoffMs(int refusalsInARow)
    {
      if (refusalsInARow <= 0)
      {
        return 0;
      }

      // Shifted no further than the cap needs, so a long run of refusals cannot overflow.
      var doublings = Math.Min(refusalsInARow - 1, 16);
      return Math.Min(MaxBackoffMs, FirstBackoffMs << doublings);
    }

    /// <summary>
    /// Checks whether a request may be made now.
    /// </summary>
    /// <param name="now">The current tick.</param>
    /// <returns>True when enough time has passed since the last request and answer.</returns>
    public bool CanRequest(long now)
    {
      return now >= this.NextRequestTick;
    }

    /// <summary>
    /// Notes that Market Terror has just asked the board for something.
    /// </summary>
    /// <param name="now">The current tick.</param>
    public void NoteRequest(long now)
    {
      lock (this.gate)
      {
        this.lastRequestTick = now;
      }
    }

    /// <summary>
    /// Notes how the board answered a listings request.
    /// </summary>
    /// <param name="accepted">True when the request went through, false when it was refused.</param>
    /// <param name="now">The current tick.</param>
    public void NoteAnswer(bool accepted, long now)
    {
      lock (this.gate)
      {
        this.heardAnswer = true;
        this.Answer(accepted, now);
      }
    }

    /// <summary>
    /// Notes that a request Market Terror made was never answered at all, which is paced like a refusal
    /// since nothing says the board was ready for it.
    /// </summary>
    /// <param name="now">The current tick.</param>
    public void NoteUnanswered(long now)
    {
      lock (this.gate)
      {
        this.Answer(false, now);
      }
    }

    /// <summary>
    /// Says how the latest answer since a point in time went.
    /// </summary>
    /// <param name="since">The tick to look from, such as when a request was made.</param>
    /// <returns>How the latest answer at or after that tick went, or none when there was none.</returns>
    public ListingsAnswer AnswerSince(long since)
    {
      lock (this.gate)
      {
        if (this.lastAnswerTick < since)
        {
          return ListingsAnswer.None;
        }

        return this.lastAnswerAccepted ? ListingsAnswer.Accepted : ListingsAnswer.Refused;
      }
    }

    /// <summary>
    /// Writes an answer down. Callers hold the lock.
    /// </summary>
    /// <param name="accepted">True when the request went through.</param>
    /// <param name="now">The current tick.</param>
    private void Answer(bool accepted, long now)
    {
      this.lastAnswerTick = now;
      this.lastAnswerAccepted = accepted;

      if (accepted)
      {
        this.refusals = 0;
        return;
      }

      this.lastRefusalTick = now;
      this.refusals++;
    }
  }
}
