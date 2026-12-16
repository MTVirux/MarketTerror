// <copyright file="BuyResult.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Models.ShoppingList
{
  /// <summary>
  /// How a buy attempt ended.
  /// </summary>
  public sealed class BuyResult
  {
    private BuyResult(bool success, bool unconfirmed, double unitPrice, long quantity, bool hq, string reason, bool stale = false, bool throttled = false, bool congested = false)
    {
      this.Success = success;
      this.Unconfirmed = unconfirmed;
      this.UnitPrice = unitPrice;
      this.Quantity = quantity;
      this.Hq = hq;
      this.Reason = reason;
      this.Stale = stale;
      this.Throttled = throttled;
      this.Congested = congested;
    }

    /// <summary>Gets a value indicating whether the item was bought.</summary>
    public bool Success { get; }

    /// <summary>
    /// Gets a value indicating whether the purchase was confirmed but the server never said whether it
    /// went through, so the gil may or may not have been spent.
    /// </summary>
    public bool Unconfirmed { get; }

    /// <summary>Gets the per-unit price that was paid, or might have been, or 0 when nothing was bought.</summary>
    public double UnitPrice { get; }

    /// <summary>Gets the size of the stack that was bought, or might have been, or 0 when nothing was bought.</summary>
    public long Quantity { get; }

    /// <summary>Gets a value indicating whether the stack bought is high quality.</summary>
    public bool Hq { get; }

    /// <summary>Gets the gil the whole stack cost, or might have, or 0 when nothing was bought.</summary>
    public double Total => this.UnitPrice * this.Quantity;

    /// <summary>Gets the reason nothing was bought, or an empty string on success.</summary>
    public string Reason { get; }

    /// <summary>
    /// Gets a value indicating whether the attempt was given up on because the listings window the last
    /// purchase left up had gone, or no longer showed the item's listings, so they have to be asked for again.
    /// </summary>
    public bool Stale { get; }

    /// <summary>
    /// Gets a value indicating whether the attempt never got to the listing because the board refused
    /// to send its listings, or never answered the request for them, so it is tried again once the
    /// board's throttle allows.
    /// </summary>
    public bool Throttled { get; }

    /// <summary>
    /// Gets a value indicating whether the listing was never got to because the game would not let the
    /// character travel to its world, which is congested.
    /// </summary>
    public bool Congested { get; }

    /// <summary>
    /// Builds the result of a purchase that went through.
    /// </summary>
    /// <param name="unitPrice">The per-unit price that was paid.</param>
    /// <param name="quantity">The size of the stack that was bought.</param>
    /// <param name="hq">Whether the stack is high quality.</param>
    /// <returns>The result.</returns>
    public static BuyResult Bought(double unitPrice, long quantity, bool hq) => new BuyResult(true, false, unitPrice, quantity, hq, string.Empty);

    /// <summary>
    /// Builds the result of a purchase that was confirmed but never answered by the server.
    /// </summary>
    /// <param name="unitPrice">The per-unit price it would have cost.</param>
    /// <param name="quantity">The size of the stack it was for.</param>
    /// <param name="hq">Whether the stack is high quality.</param>
    /// <param name="reason">What happened, phrased to be printed in chat.</param>
    /// <returns>The result.</returns>
    public static BuyResult Unanswered(double unitPrice, long quantity, bool hq, string reason) => new BuyResult(false, true, unitPrice, quantity, hq, reason);

    /// <summary>
    /// Builds the result of a purchase that did not happen.
    /// </summary>
    /// <param name="reason">Why nothing was bought, phrased to be printed in chat.</param>
    /// <returns>The result.</returns>
    public static BuyResult Failed(string reason) => new BuyResult(false, false, 0, 0, false, reason);

    /// <summary>
    /// Builds the result of a purchase that never started because the listings window the last purchase
    /// left up had gone, or no longer showed the item's listings.
    /// </summary>
    /// <returns>The result.</returns>
    public static BuyResult StaleListings() => new BuyResult(false, false, 0, 0, false, "the board's listings were no longer up", true);

    /// <summary>
    /// Builds the result of a purchase that never started because the board would not send its listings.
    /// </summary>
    /// <param name="reason">What the board did, phrased to be printed in chat.</param>
    /// <returns>The result.</returns>
    public static BuyResult ListingsWithheld(string reason) => new BuyResult(false, false, 0, 0, false, reason, throttled: true);

    /// <summary>
    /// Builds the result of a purchase that never started because the listing's world is congested, so
    /// the game would not let the character travel there.
    /// </summary>
    /// <param name="world">The congested world.</param>
    /// <returns>The result.</returns>
    public static BuyResult WorldCongested(string world) => new BuyResult(false, false, 0, 0, false, $"{world} is congested, so the run skipped it", congested: true);
  }
}
