// <copyright file="WorldCongestion.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Helpers
{
  using System;
  using System.Collections.Generic;
  using System.Linq;

  /// <summary>
  /// Recognises the game turning a World Visit away because the destination is congested.
  /// </summary>
  /// <remarks>
  /// The game says so with rows of its LogMessage sheet, which are the same in every client language by
  /// id, so they are known by id rather than by their English text. The same rows also come up as an
  /// error toast, which carries only the text, so that is matched against the rows' text in the
  /// client's own language.
  /// </remarks>
  internal static class WorldCongestion
  {
    /// <summary>
    /// The LogMessage rows that turn a World Visit away because of congestion.
    /// </summary>
    /// <remarks>
    /// In the English client they read:
    /// <list type="bullet">
    /// <item><description>9419: This World is experiencing congestion. Characters from other Worlds cannot visit at this time.</description></item>
    /// <item><description>9420: Destination unavailable due to World congestion.</description></item>
    /// <item><description>9426: This World is experiencing congestion. All character movement has been restricted at this time.</description></item>
    /// <item><description>9427: This World is experiencing congestion. Character movement is limited at this time.</description></item>
    /// </list>
    /// </remarks>
    public static readonly IReadOnlyList<uint> MessageIds = new uint[] { 9419, 9420, 9426, 9427 };

    /// <summary>
    /// Checks whether a LogMessage row is one that turns a World Visit away because of congestion.
    /// </summary>
    /// <param name="logMessageId">The row id of the message.</param>
    /// <returns>True when the message says the destination is congested.</returns>
    public static bool IsCongestion(uint logMessageId)
    {
      return MessageIds.Contains(logMessageId);
    }

    /// <summary>
    /// Reduces a message to the letters and digits it is made of, in lower case, so the text an error
    /// toast shows can be compared with the text of a LogMessage row.
    /// </summary>
    /// <param name="text">The message.</param>
    /// <returns>The letters and digits of the message.</returns>
    /// <remarks>
    /// The French and German rows break their longer words with soft hyphens, which a toast can carry
    /// as a hyphen, as nothing or as the character itself, and a row can wrap where a toast does not.
    /// Whole sentences are compared, so nothing is lost by leaving the rest out.
    /// </remarks>
    public static string Normalise(string text)
    {
      ArgumentNullException.ThrowIfNull(text);

      return new string(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    }

    /// <summary>
    /// Checks whether the text of an error toast is one of the congestion messages.
    /// </summary>
    /// <param name="toast">The text the toast shows.</param>
    /// <param name="congestionTexts">The congestion messages, already passed through <see cref="Normalise"/>.</param>
    /// <returns>True when the toast says the destination is congested.</returns>
    public static bool IsCongestion(string toast, IReadOnlyCollection<string> congestionTexts)
    {
      ArgumentNullException.ThrowIfNull(congestionTexts);

      var text = Normalise(toast);

      return text.Length > 0 && congestionTexts.Contains(text, StringComparer.Ordinal);
    }
  }
}
