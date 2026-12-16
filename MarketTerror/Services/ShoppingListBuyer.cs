// <copyright file="ShoppingListBuyer.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.Services
{
  using System;
  using System.Collections.Generic;
  using System.Diagnostics.CodeAnalysis;
  using System.Globalization;
  using System.Linq;
  using MarketTerror.Helpers;
  using MarketTerror.Models.ShoppingList;

  /// <summary>
  /// Buys the listings shopping list entries resolved to, off the Market Board, one at a time.
  /// </summary>
  /// <remarks>
  /// A run is ordered by how far it has to travel - the current world first, then the rest of the
  /// data centre, then the rest of the region, then anywhere else with Oceania last - and listings on
  /// the same world, and worlds on the same data centre, are kept together so each is only travelled
  /// to once. An entry's listings are spread through that order along with everyone else's, since
  /// the entry itself is never somewhere: only its listings are. A world the game will not let the
  /// character travel to because it is congested is skipped, with every listing on it, for the rest
  /// of the run.
  /// </remarks>
  public sealed class ShoppingListBuyer : IDisposable
  {
    /// <summary>
    /// How many times in a row a listing's listings may be asked for and withheld before the run stops,
    /// since every listing left needs the board to send its listings too. With the throttle doubling its
    /// wait after every refusal, this gives the board a couple of minutes to come round.
    /// </summary>
    private const int MaxListingsAttempts = 6;

    private readonly MarketTerrorPlugin plugin;

    private readonly MarketBoardPurchase purchase;

    private readonly MarketBoardRefresh refresh;

    private readonly Queue<BuyJob> queue = new Queue<BuyJob>();

    /// <summary>
    /// How many listings of each entry the run still has to get through, so an entry is only
    /// reported once it is finished with.
    /// </summary>
    private readonly Dictionary<ListingEntry, int> outstanding = new Dictionary<ListingEntry, int>();

    /// <summary>
    /// How many listings of each entry the run started with, so the progress line can count them off.
    /// A run started from one listing has fewer of them than the entry currently resolves to.
    /// </summary>
    private readonly Dictionary<ListingEntry, int> planned = new Dictionary<ListingEntry, int>();

    /// <summary>
    /// The stack the server says the run bought off each listing, which is not the listing's own when the
    /// row clicked turned out to be a different listing.
    /// </summary>
    private readonly Dictionary<ResolvedListing, long> boughtStacks = new Dictionary<ResolvedListing, long>();

    /// <summary>
    /// The worlds the game would not let the run travel to because they are congested, which the run
    /// does not try again.
    /// </summary>
    private readonly HashSet<string> congestedWorlds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private string boardWorld = string.Empty;

    /// <summary>
    /// The item the board is showing, and whether anything of it has been bought there, so a
    /// refresh only runs once the run is finished with that item on that world.
    /// </summary>
    private string boardItemName = string.Empty;

    private uint boardItemId;

    private bool boughtOnBoard;

    /// <summary>
    /// Whether the listing in flight is being bought off a listings window the last purchase left up,
    /// and whether the board turned out to still be holding that purchase's listings.
    /// </summary>
    private bool reusingListings;

    private bool listingsWentStale;

    /// <summary>
    /// How many times in a row the listing in flight has had its listings withheld.
    /// </summary>
    private int listingsAttempts;

    /// <summary>
    /// Whether the run is holding off until the board's throttle lets it ask for listings again.
    /// </summary>
    private bool waitingOnThrottle;

    /// <summary>
    /// When the run last set out to open a listing's listings, so a refusal is only put down to a
    /// click that attempt made.
    /// </summary>
    private long attemptTick;

    /// <summary>
    /// Whether the run's prices have the gil sales tax folded in, which is what the board is checked against.
    /// </summary>
    private bool withSalesTax;

    /// <summary>
    /// Why the run stopped early, or an empty string while it is still working through its queue.
    /// </summary>
    private string stopReason = string.Empty;

    /// <summary>
    /// Whether a finished listing is being handed to <see cref="ListingFinished"/>, so a cancel from in
    /// there leaves settling the run to whoever is handing it over, which moves on to the next listing anyway.
    /// </summary>
    private bool reporting;

    private bool isDisposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShoppingListBuyer"/> class.
    /// </summary>
    /// <param name="plugin">The plugin instance.</param>
    public ShoppingListBuyer(MarketTerrorPlugin plugin)
    {
      this.plugin = plugin ?? throw new ArgumentNullException(nameof(plugin));

      this.purchase = new MarketBoardPurchase(
        this.plugin.Framework,
        this.plugin.GameGui,
        this.plugin.MarketBoard,
        this.plugin.Log,
        this.plugin.MarketBoardThrottle,
        () => this.withSalesTax);

      this.refresh = new MarketBoardRefresh(
        this.plugin.Framework,
        this.plugin.GameGui,
        this.plugin.MarketBoard,
        this.plugin.Log,
        this.plugin.MarketBoardThrottle,
        this.plugin.AutoSearch);

      this.plugin.Framework.Update += this.OnFrameworkUpdate;
      this.plugin.LifestreamTravel.WorldCongested += this.OnWorldCongested;
    }

    /// <summary>
    /// Raised once for every listing a run is done with, whether it was bought, failed or skipped,
    /// after the listing's outcome has been written.
    /// </summary>
    internal event Action<ListingEntry, ResolvedListing, BuyResult>? ListingFinished;

    /// <summary>
    /// Raised once when a run ends, after it has stopped, with an empty string when it worked through
    /// its queue and otherwise why it stopped early.
    /// </summary>
    internal event Action<string>? RunFinished;

    /// <summary>
    /// Gets a value indicating whether a run is going.
    /// </summary>
    public bool IsRunning { get; private set; }

    /// <summary>
    /// Gets the name of the item being bought right now.
    /// </summary>
    public string CurrentItemName { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the number of listings the run has finished with.
    /// </summary>
    public int Done { get; private set; }

    /// <summary>
    /// Gets the number of listings the run started with.
    /// </summary>
    public int Total { get; private set; }

    /// <summary>
    /// Gets the gil the run has spent so far.
    /// </summary>
    public double Spent { get; private set; }

    /// <summary>
    /// Gets the most gil the run may spend, or 0 when it has no cap.
    /// </summary>
    public double SpendCap { get; private set; }

    /// <summary>
    /// Gets the entry being bought right now, or null when no run is going.
    /// </summary>
    public ListingEntry? CurrentEntry { get; private set; }

    /// <summary>
    /// Gets the resolved listing being bought right now, or null when no run is going.
    /// </summary>
    public ResolvedListing? CurrentListing { get; private set; }

    /// <summary>
    /// Gets the worlds the run is skipping because the game would not let it travel there for congestion.
    /// </summary>
    public IReadOnlyCollection<string> CongestedWorlds => this.congestedWorlds;

    private MarketBoardThrottle Throttle => this.plugin.MarketBoardThrottle;

    /// <summary>
    /// Checks whether a run has still to get to a resolved listing.
    /// </summary>
    /// <param name="listing">The listing to look for.</param>
    /// <returns>True when the listing is waiting in the queue, the one in flight included.</returns>
    public bool IsQueued(ResolvedListing listing)
    {
      return this.IsRunning && this.queue.Any(job => ReferenceEquals(job.Listing, listing));
    }

    /// <summary>
    /// Checks whether an entry can be bought, and says why when it cannot.
    /// </summary>
    /// <param name="entry">The entry to check.</param>
    /// <param name="reason">Why the entry cannot be bought, or an empty string when it can.</param>
    /// <returns>True when the entry can be bought.</returns>
    public bool CanBuy(ListingEntry entry, out string reason)
    {
      ArgumentNullException.ThrowIfNull(entry);

      if (!this.plugin.Config.ShoppingListBuyEnabled)
      {
        reason = "Buying from the shopping list is switched off in the settings.";
        return false;
      }

      if (this.IsRunning)
      {
        reason = "A buy run is already going.";
        return false;
      }

      if (this.plugin.ShoppingListBulkAdd.IsRunning)
      {
        reason = "The list is still being added to or priced.";
        return false;
      }

      // A run that is already going travels through the main menu, so only the start is guarded.
      if (!this.plugin.ClientState.IsLoggedIn)
      {
        reason = "No character is logged in.";
        return false;
      }

      if (entry.Refreshing)
      {
        reason = "This entry is being priced again.";
        return false;
      }

      if (this.plugin.Config.SkipUnlockedWhenBuying && ItemUnlock.IsUnlocked(this.plugin.PlayerState, entry.SourceItem) == true)
      {
        reason = "This character has already unlocked this item.";
        return false;
      }

      var live = entry.Live.ToArray();

      if (live.Length == 0)
      {
        reason = "Nothing on sale to buy.";
        return false;
      }

      // The board is asked for a stack of an exact size, so a listing whose size was never recorded
      // has nothing to ask for.
      if (live.All(listing => listing.Quantity <= 0))
      {
        reason = "Refresh to record the stack size.";
        return false;
      }

      reason = string.Empty;
      return true;
    }

    /// <summary>
    /// Buys every listing a single entry resolved to.
    /// </summary>
    /// <param name="entry">The entry to buy.</param>
    public void BuyOne(ListingEntry entry)
    {
      this.BuyAll(new[] { entry });
    }

    /// <summary>
    /// Buys one of an entry's listings, leaving the rest of the entry for later.
    /// </summary>
    /// <param name="entry">The entry the listing belongs to.</param>
    /// <param name="listing">The listing to buy.</param>
    public void BuyListing(ListingEntry entry, ResolvedListing listing)
    {
      ArgumentNullException.ThrowIfNull(entry);
      ArgumentNullException.ThrowIfNull(listing);

      if (listing.Gone || listing.Bought || !this.CanBuy(entry, out _))
      {
        return;
      }

      // Two buys without a refresh in between would otherwise report the first one's result again.
      listing.Outcome = BuyOutcome.None;
      listing.FailReason = string.Empty;
      listing.Paid = null;

      this.Start(new[] { new BuyJob(entry, listing) }, spendCap: 0, forceSalesTax: false);
    }

    /// <summary>
    /// Buys every listing of every entry it is handed, cheapest travel first.
    /// </summary>
    /// <param name="entries">The entries to buy, which can be one entry, one node's worth, or the whole list.</param>
    /// <param name="spendCap">The most gil the run may spend, or 0 for no cap.</param>
    /// <param name="forceSalesTax">True to price the run with the gil sales tax folded in, whatever the settings say.</param>
    /// <returns>True when a run was started.</returns>
    /// <remarks>The run's events can be raised before this returns, when listings fail or are skipped straight away.</remarks>
    public bool BuyAll(IEnumerable<ListingEntry> entries, double spendCap = 0, bool forceSalesTax = false)
    {
      ArgumentNullException.ThrowIfNull(entries);

      if (this.IsRunning)
      {
        return false;
      }

      if (!this.plugin.ClientState.IsLoggedIn)
      {
        return false;
      }

      var jobs = new List<BuyJob>();
      var skipped = new List<(string Name, string Reason)>();

      foreach (var entry in entries)
      {
        if (!this.CanBuy(entry, out var why))
        {
          skipped.Add((entry.SourceItem.Name.ExtractText(), why));
          continue;
        }

        jobs.AddRange(Jobs(entry));
      }

      if (skipped.Count > 0)
      {
        this.plugin.ChatGui.Print($"Skipped {skipped.Count} shopping list entries that cannot be bought yet:");

        foreach (var group in skipped.GroupBy(skip => skip.Reason, StringComparer.Ordinal))
        {
          var who = group.Count() == 1 ? group.First().Name : $"{group.Count()} entries";
          this.plugin.ChatGui.Print($"  {who}: {group.Key}");
        }
      }

      if (jobs.Count == 0)
      {
        return false;
      }

      this.Start(jobs, spendCap, forceSalesTax);
      return true;
    }

    /// <summary>
    /// Stops the run after the listing that is in flight.
    /// </summary>
    public void Cancel()
    {
      if (this.IsRunning)
      {
        this.stopReason = "cancelled";
      }

      this.queue.Clear();
      this.waitingOnThrottle = false;
      this.plugin.AutoSearch.Disarm();
      this.refresh.Cancel();
      this.purchase.Cancel();

      // Neither of those fires a continuation when nothing is in flight, so settle the run here. A
      // purchase that was already confirmed keeps going, and settles the run when it reports.
      if (this.IsRunning && !this.purchase.IsRunning && !this.reporting)
      {
        this.StartNext();
      }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
      if (this.isDisposed)
      {
        return;
      }

      this.plugin.Framework.Update -= this.OnFrameworkUpdate;
      this.plugin.LifestreamTravel.WorldCongested -= this.OnWorldCongested;
      this.queue.Clear();
      this.waitingOnThrottle = false;
      this.outstanding.Clear();
      this.planned.Clear();
      this.boughtStacks.Clear();
      this.congestedWorlds.Clear();
      this.purchase.Dispose();
      this.refresh.Dispose();
      this.isDisposed = true;
    }

    private static string TieBreak(string region)
    {
      // Oceania is the most expensive hop, so it goes last inside the "somewhere else" bucket.
      return string.Equals(region, WorldRegions.Oceania, StringComparison.Ordinal) ? "1" : "0";
    }

    /// <summary>
    /// Breaks an entry into the listings a run has to go and buy for it.
    /// </summary>
    /// <param name="entry">The entry to break up.</param>
    /// <returns>One job per listing the entry still has on sale.</returns>
    private static BuyJob[] Jobs(ListingEntry entry)
    {
      var live = entry.Live.ToArray();

      // Two runs without a refresh in between would otherwise report the first run's results again.
      // Bought listings keep theirs, so they stay off the board.
      foreach (var listing in live)
      {
        listing.Outcome = BuyOutcome.None;
        listing.FailReason = string.Empty;
        listing.Paid = null;
      }

      // Cheapest first, so a run that is cancelled part way through has bought the best of them.
      return live
        .OrderBy(listing => listing.Price)
        .Select(listing => new BuyJob(entry, listing))
        .ToArray();
    }

    private static string Quality(bool hq)
    {
      return hq ? "HQ" : "NQ";
    }

    /// <summary>
    /// Names a listing by the retainer selling it and the world it is on.
    /// </summary>
    /// <param name="listing">The listing to name.</param>
    /// <returns>The text a chat line calls it.</returns>
    private static string Where(ResolvedListing listing)
    {
      return listing.RetainerName.Length > 0
        ? $"{listing.RetainerName} on {listing.World}"
        : $"the listing on {listing.World}";
    }

    private static string Gil(double value)
    {
      return value.ToString("N0", CultureInfo.CurrentCulture);
    }

    /// <summary>
    /// Queues up a run's listings and sets it going.
    /// </summary>
    /// <param name="jobs">The listings to buy.</param>
    /// <param name="spendCap">The most gil the run may spend, or 0 for no cap.</param>
    /// <param name="forceSalesTax">True to price the run with the gil sales tax folded in, whatever the settings say.</param>
    private void Start(IEnumerable<BuyJob> jobs, double spendCap, bool forceSalesTax)
    {
      this.outstanding.Clear();
      this.planned.Clear();
      this.boughtStacks.Clear();

      // A world that was congested last run may not be any more, so every run tries it once.
      this.congestedWorlds.Clear();

      foreach (var job in this.Order(jobs))
      {
        this.queue.Enqueue(job);

        var count = this.outstanding.GetValueOrDefault(job.Entry) + 1;
        this.outstanding[job.Entry] = count;
        this.planned[job.Entry] = count;
      }

      this.IsRunning = true;
      this.Done = 0;
      this.Total = this.queue.Count;
      this.Spent = 0;
      this.SpendCap = spendCap;
      this.withSalesTax = forceSalesTax || !this.plugin.Config.NoGilSalesTax;
      this.stopReason = string.Empty;
      this.listingsAttempts = 0;
      this.waitingOnThrottle = false;
      this.ForgetBoardItem();

      this.StartNext();
    }

    private IEnumerable<BuyJob> Order(IEnumerable<BuyJob> jobs)
    {
      // Going from one visited data centre to another passes through the home world, so worlds are
      // grouped by data centre before their names are compared.
      return jobs
        .Select(job =>
        {
          var world = this.plugin.WorldCatalogue.Find(job.World);

          return new
          {
            Job = job,
            Tier = this.TravelTier(job.World),
            Region = world?.Region ?? string.Empty,
            DataCentre = world?.DataCentre ?? string.Empty,
          };
        })
        .OrderBy(step => step.Tier)
        .ThenBy(step => TieBreak(step.Region), StringComparer.Ordinal)
        .ThenBy(step => step.Region, StringComparer.Ordinal)
        .ThenBy(step => step.DataCentre, StringComparer.Ordinal)
        .ThenBy(step => step.Job.World, StringComparer.Ordinal)
        .Select(step => step.Job);
    }

    /// <summary>
    /// Scores how far a world is from the one the player is standing on.
    /// </summary>
    /// <param name="world">The world to score.</param>
    /// <returns>0 for the current world, 1 for its data centre, 2 for its region, 3 for anywhere else.</returns>
    private int TravelTier(string world)
    {
      var current = PlayerWorld.CurrentName(this.plugin.PlayerState);

      if (string.Equals(world, current, StringComparison.OrdinalIgnoreCase))
      {
        return 0;
      }

      var target = this.plugin.WorldCatalogue.Find(world);
      var here = this.plugin.WorldCatalogue.Find(current);

      if (target == null || here == null)
      {
        return 3;
      }

      if (string.Equals(target.DataCentre, here.DataCentre, StringComparison.Ordinal))
      {
        return 1;
      }

      return string.Equals(target.Region, here.Region, StringComparison.Ordinal) ? 2 : 3;
    }

    private void StartNext()
    {
      // A listing on a congested world, or that could take the run over its spend cap, is skipped without
      // travelling for it. The skips are settled in a loop, since going through Report would recurse once
      // for every one of them.
      while (this.queue.Count > 0 && this.Skip(this.queue.Peek()) is { } skipped)
      {
        this.Settle(this.queue.Peek(), skipped);
      }

      if (this.TryRefreshBoardItem())
      {
        return;
      }

      // Travel goes through the main menu, so a run only stops when the next job comes round with nobody logged in.
      if (this.queue.Count > 0 && !this.plugin.ClientState.IsLoggedIn)
      {
        this.queue.Clear();
        this.stopReason = "no character is logged in";
        this.plugin.ChatGui.Print("Stopped buying: no character is logged in.");
      }

      if (this.queue.Count == 0)
      {
        // A continuation that fires late can land here again after the run has already ended.
        var wasRunning = this.IsRunning;
        var reason = this.stopReason;

        this.purchase.CloseBoard();
        this.waitingOnThrottle = false;
        this.IsRunning = false;
        this.CurrentItemName = string.Empty;
        this.CurrentEntry = null;
        this.CurrentListing = null;
        this.ForgetBoardItem();
        this.outstanding.Clear();
        this.planned.Clear();
        this.boughtStacks.Clear();
        this.congestedWorlds.Clear();

        if (wasRunning)
        {
          this.RunFinished?.Invoke(reason);
        }

        return;
      }

      var job = this.queue.Peek();
      var sameBoard = string.Equals(this.boardWorld, job.World, StringComparison.OrdinalIgnoreCase);

      if (this.boardWorld.Length > 0 && !sameBoard)
      {
        this.purchase.CloseBoard();
      }

      this.CurrentItemName = this.Describe(job);
      this.CurrentEntry = job.Entry;
      this.CurrentListing = job.Listing;

      var sameBoardItem = sameBoard && this.boardItemId == job.Entry.SourceItem.RowId;

      // Another listing of the same item, and the last purchase left the listings up: buy straight
      // off them, less what this run has already bought off them. The listings stay open for as long
      // as the item has listings left to buy on this world.
      var reuse = sameBoardItem && !this.listingsWentStale && this.purchase.IsListingsWindowOpen;

      // Anything else asks the server for listings. On the board that is already open, the run holds
      // off until the board's throttle allows, so whatever it is showing stays up in the meantime.
      if (!reuse && sameBoard && this.WaitForThrottle($"asking for the listings of {job.Entry.SourceItem.Name.ExtractText()}"))
      {
        return;
      }

      this.reusingListings = reuse;
      this.listingsWentStale = false;

      if (this.reusingListings)
      {
        this.OnSearchFinished(job, true);
        return;
      }

      this.attemptTick = Environment.TickCount64;

      // Same item, but the listings have gone or have to come from the server again: they only
      // have to be opened again rather than searched for from scratch.
      if (sameBoardItem
        && this.plugin.MarketBoardContext.TryReopenListingsForBuy(job.World, job.Entry.SourceItem, opened => this.OnSearchFinished(job, opened)))
      {
        return;
      }

      this.plugin.MarketBoardContext.GoToMarketBoardForBuy(job.World, job.Entry.SourceItem, opened => this.OnSearchFinished(job, opened));
    }

    /// <summary>
    /// Opens the listings and sales history of the item the board is showing, once the run has bought
    /// everything it wanted of it on that world.
    /// </summary>
    /// <returns>True when a refresh was started, which calls back into <see cref="StartNext"/> when it ends.</returns>
    /// <remarks>
    /// Buying takes the listing off the board without anything asking for the board again, so a
    /// Universalis uploader would otherwise keep serving the listing that has just been bought.
    /// </remarks>
    private bool TryRefreshBoardItem()
    {
      if (!this.boughtOnBoard || !this.plugin.Config.RefreshListingsAfterBuy)
      {
        return false;
      }

      // More of the same item still to buy on the same world: that buy waits for the board to send
      // its listings again anyway, which is all an uploader needs.
      if (this.queue.Count > 0)
      {
        var next = this.queue.Peek();

        if (next.Entry.SourceItem.RowId == this.boardItemId
          && string.Equals(next.World, this.boardWorld, StringComparison.OrdinalIgnoreCase))
        {
          return false;
        }
      }

      // Only there for the uploaders, so it is not worth adding to the load on a board that is
      // already turning requests away.
      if (this.Throttle.Refusals > 0)
      {
        this.plugin.Log.Debug($"Not refreshing the listings of \"{this.boardItemName}\": the Market Board is refusing requests");
        this.boughtOnBoard = false;
        return false;
      }

      if (this.WaitForThrottle($"refreshing the listings of {this.boardItemName}"))
      {
        return true;
      }

      var name = this.boardItemName;
      var id = this.boardItemId;

      this.boughtOnBoard = false;
      this.refresh.Start(name, id, this.Continue);
      return true;
    }

    /// <summary>
    /// Holds the run off until the board's throttle allows another request, when it does not yet.
    /// </summary>
    /// <param name="before">What the run is about to do, for the log.</param>
    /// <returns>True when the run is waiting, and goes on through <see cref="StartNext"/> once the throttle allows.</returns>
    private bool WaitForThrottle(string before)
    {
      var now = Environment.TickCount64;

      if (this.Throttle.CanRequest(now))
      {
        return false;
      }

      if (!this.waitingOnThrottle)
      {
        this.waitingOnThrottle = true;
        this.plugin.Log.Debug($"Waiting {(this.Throttle.NextRequestTick - now) / 1000.0:F1}s for the Market Board's throttle before {before}");
      }

      return true;
    }

    /// <summary>
    /// Goes on with a run that was waiting for the board's throttle, once it allows another request.
    /// </summary>
    /// <param name="framework">The framework.</param>
    private void OnFrameworkUpdate(Dalamud.Plugin.Services.IFramework framework)
    {
      if (!this.waitingOnThrottle || !this.Throttle.CanRequest(Environment.TickCount64))
      {
        return;
      }

      this.waitingOnThrottle = false;

      if (this.IsRunning)
      {
        this.Continue();
      }
    }

    /// <summary>
    /// Works out whether a listing is to be skipped without travelling for it.
    /// </summary>
    /// <param name="job">The listing about to be bought.</param>
    /// <returns>How the skipped listing ends, or null when it is to be bought.</returns>
    private BuyResult? Skip(BuyJob job)
    {
      if (this.congestedWorlds.Contains(job.World))
      {
        return BuyResult.WorldCongested(job.World);
      }

      if (this.BreaksSpendCap(job))
      {
        return BuyResult.Failed($"skipped so the run stays under its spend cap of {Gil(this.SpendCap)} gil");
      }

      return null;
    }

    /// <summary>
    /// Takes a world the game would not let the run travel to off the rest of the run.
    /// </summary>
    /// <param name="world">The congested world.</param>
    /// <remarks>
    /// Raised before the listing the trip was for hears its listings never opened, so that listing is
    /// put down to the congestion as well, and the rest of the world's listings are skipped as the run
    /// comes to them.
    /// </remarks>
    private void OnWorldCongested(string world)
    {
      if (!this.IsRunning || !this.congestedWorlds.Add(world))
      {
        return;
      }

      var left = this.queue.Count(job => string.Equals(job.World, world, StringComparison.OrdinalIgnoreCase));
      var listings = left == 1 ? "1 listing" : $"{left} listings";

      this.plugin.Log.Information($"Skipping {world} for the rest of the buy run: it is congested, with {listings} left on it");
      this.plugin.ChatGui.Print($"Skipping {world} for the rest of this buy run: it is congested, so {listings} there will not be bought.");
    }

    /// <summary>
    /// Checks whether buying a listing could take the run over its spend cap.
    /// </summary>
    /// <param name="job">The listing about to be bought.</param>
    /// <returns>True when the run has a cap and the most the listing may cost would break it.</returns>
    private bool BreaksSpendCap(BuyJob job)
    {
      return this.SpendCap > 0 && this.Spent + Math.Ceiling(job.Price * job.Quantity) > this.SpendCap;
    }

    /// <summary>
    /// Moves on to the next listing, ending the run when that throws rather than leaving it stuck.
    /// </summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A run that throws while moving on must still end")]
    private void Continue()
    {
      try
      {
        this.StartNext();
      }
      catch (Exception ex)
      {
        this.plugin.Log.Error(ex, "The buy run stopped on an unexpected error.");
        this.queue.Clear();
        this.boughtOnBoard = false;
        this.stopReason = $"stopped on an unexpected error: {ex.Message}";
        this.StartNext();
      }
    }

    /// <summary>
    /// Forgets which item the board is showing, so nothing is refreshed once it has been closed.
    /// </summary>
    private void ForgetBoardItem()
    {
      this.boardWorld = string.Empty;
      this.boardItemName = string.Empty;
      this.boardItemId = 0;
      this.boughtOnBoard = false;
      this.reusingListings = false;
      this.listingsWentStale = false;
    }

    /// <summary>
    /// Names what is being bought, counting the listings off for an entry that has more than one.
    /// </summary>
    /// <param name="job">The job about to start.</param>
    /// <returns>The text the progress line shows.</returns>
    private string Describe(BuyJob job)
    {
      var name = job.Entry.SourceItem.Name.ExtractText();
      var queued = this.planned.GetValueOrDefault(job.Entry);

      if (queued <= 1)
      {
        return name;
      }

      var left = this.outstanding.GetValueOrDefault(job.Entry);

      return $"{name} (listing {queued - left + 1} of {queued})";
    }

    private void OnSearchFinished(BuyJob job, bool opened)
    {
      if (!opened && this.congestedWorlds.Contains(job.World))
      {
        // The trip was called off because the game would not let the character travel there.
        this.Report(job, BuyResult.WorldCongested(job.World));
        return;
      }

      if (!opened)
      {
        // A click the board turned away never opened anything, but the listing has not been tried.
        var clicked = this.Throttle.LastRequestTick;
        var refused = clicked >= this.attemptTick && this.Throttle.AnswerSince(clicked) == ListingsAnswer.Refused;

        var result = refused
          ? BuyResult.ListingsWithheld("the Market Board said to wait and try again instead of opening its listings")
          : BuyResult.Failed($"the Market Board never opened its listings on {job.World}");

        this.Report(job, result);
        return;
      }

      this.boardWorld = job.World;
      this.boardItemId = job.Entry.SourceItem.RowId;
      this.boardItemName = job.Entry.SourceItem.Name.ExtractText();

      this.purchase.Start(
        new BuyRequest(job.Entry.SourceItem.RowId, job.Entry.SourceItem.Name.ExtractText(), job.Hq, job.Quantity, job.Price),
        result => this.Report(job, result),
        this.reusingListings);
    }

    private void Report(BuyJob job, BuyResult result)
    {
      // The listings the last purchase left up have gone, so this job has not been tried yet. It asks
      // for them once more, and that answer settles it one way or the other.
      if (result.Stale)
      {
        this.listingsWentStale = true;
        this.Continue();
        return;
      }

      if (result.Throttled)
      {
        this.RetryListings(job, result.Reason);
        return;
      }

      this.Settle(job, result);
      this.Continue();
    }

    /// <summary>
    /// Asks for a listing's listings again once the board's throttle allows, or stops the run when the
    /// board has kept them back too many times in a row.
    /// </summary>
    /// <param name="job">The listing whose listings were withheld.</param>
    /// <param name="reason">What the board did.</param>
    private void RetryListings(BuyJob job, string reason)
    {
      this.listingsAttempts++;

      if (this.listingsAttempts >= MaxListingsAttempts)
      {
        // Every listing left needs listings off the board too, so going on would only keep asking.
        this.plugin.Log.Warning($"Stopped buying after {this.listingsAttempts} tries at the listings of \"{job.Entry.SourceItem.Name.ExtractText()}\" on {job.World}: {reason}");
        this.plugin.ChatGui.Print($"Stopped buying: the Market Board on {job.World} would not send its listings after {this.listingsAttempts} tries ({reason}).");
        this.stopReason = $"the Market Board on {job.World} would not send its listings: {reason}";
        this.queue.Clear();
        this.Continue();
        return;
      }

      var wait = Math.Max(0, this.Throttle.NextRequestTick - Environment.TickCount64) / 1000.0;
      this.plugin.Log.Debug($"The listings of \"{job.Entry.SourceItem.Name.ExtractText()}\" on {job.World} were withheld ({reason}); asking again in {wait:F1}s, try {this.listingsAttempts + 1} of {MaxListingsAttempts}");

      // Whatever the window shows is not this item's listings, so they are asked for again rather than bought off.
      this.listingsWentStale = true;
      this.Continue();
    }

    /// <summary>
    /// Writes down how a listing ended, takes it off the queue and says so, without moving on to the next one.
    /// </summary>
    /// <param name="job">The listing that is done with.</param>
    /// <param name="result">How it ended.</param>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A listener that throws must not leave the run stuck part way through")]
    private void Settle(BuyJob job, BuyResult result)
    {
      var outcome = result.Success
        ? (result.UnitPrice < job.Price ? BuyOutcome.BoughtCheaper : BuyOutcome.Bought)
        : result.Congested ? BuyOutcome.WorldCongested : BuyOutcome.Failed;

      this.boughtOnBoard |= result.Success;

      // A purchase the server never answered may still have cost the gil, so it counts against the cap.
      if (result.Success || result.Unconfirmed)
      {
        this.Spent += result.Total;
      }

      if (result.Success)
      {
        this.boughtStacks[job.Listing] = result.Quantity;
      }

      job.Listing.Outcome = outcome;
      job.Listing.FailReason = result.Success ? string.Empty : result.Reason;
      job.Listing.Paid = result.Success ? result.UnitPrice : null;
      job.Entry.RollUpOutcome();

      var left = this.outstanding.GetValueOrDefault(job.Entry) - 1;
      this.outstanding[job.Entry] = left;

      if (left == 0)
      {
        this.PrintEntry(job.Entry);
      }

      if (this.queue.Count > 0)
      {
        this.queue.Dequeue();
      }

      this.listingsAttempts = 0;
      this.Done++;
      this.reporting = true;

      try
      {
        this.ListingFinished?.Invoke(job.Entry, job.Listing, result);
      }
      catch (Exception ex)
      {
        this.plugin.Log.Error(ex, "A listener threw while being told a listing was finished with.");
      }
      finally
      {
        this.reporting = false;
      }
    }

    /// <summary>
    /// Says in chat how an entry ended, once every listing the run wanted of it has been tried.
    /// </summary>
    /// <param name="entry">The finished entry.</param>
    private void PrintEntry(ListingEntry entry)
    {
      var name = entry.SourceItem.Name.ExtractText();
      var tried = entry.Matches.Where(m => m.Outcome != BuyOutcome.None).ToArray();
      var bought = tried.Where(m => m.Paid.HasValue).ToArray();

      if (tried.Length == 1)
      {
        var only = tried[0];

        if (bought.Length == 1)
        {
          var stack = this.BoughtStack(only);
          this.plugin.ChatGui.Print($"Bought {name} x{stack} for {Gil(only.Paid!.Value * stack)} gil");
        }
        else
        {
          this.plugin.ChatGui.Print($"Did not buy {name} x{only.Quantity} {Quality(only.Hq)} from {Where(only)}: {only.FailReason}");
        }

        return;
      }

      if (bought.Length == 0)
      {
        this.plugin.ChatGui.Print($"Did not buy {name}: none of its {tried.Length} listings could be bought");
        this.PrintReasons(tried);
        return;
      }

      var units = bought.Sum(m => this.BoughtStack(m));
      var spent = bought.Sum(m => m.Paid!.Value * this.BoughtStack(m));
      var listings = bought.Length == tried.Length
        ? $"{bought.Length} listings"
        : $"{bought.Length} of {tried.Length} listings";

      this.plugin.ChatGui.Print($"Bought {name} x{units} for {Gil(spent)} gil over {listings}");
      this.PrintReasons(tried);
    }

    /// <summary>
    /// Gets the stack bought off a listing.
    /// </summary>
    /// <param name="listing">A listing that was bought.</param>
    /// <returns>What the server said this run bought, or the listing's own stack for one bought before it.</returns>
    private long BoughtStack(ResolvedListing listing)
    {
      return this.boughtStacks.GetValueOrDefault(listing, listing.Quantity);
    }

    /// <summary>
    /// Says in chat why the listings of an entry that were not bought were left behind, one line a reason.
    /// </summary>
    /// <param name="tried">Every listing of the entry a buy was attempted on.</param>
    private void PrintReasons(IEnumerable<ResolvedListing> tried)
    {
      var failed = tried.Where(m => !m.Paid.HasValue && m.FailReason.Length > 0);

      foreach (var group in failed.GroupBy(m => m.FailReason, StringComparer.Ordinal))
      {
        var who = group.Count() == 1
          ? Where(group.First())
          : $"{group.Count()} listings";

        this.plugin.ChatGui.Print($"  {who}: {group.Key}");
      }
    }

    /// <summary>
    /// One resolved listing a buy run has to go and get.
    /// </summary>
    private sealed class BuyJob
    {
      /// <summary>
      /// Initializes a new instance of the <see cref="BuyJob"/> class.
      /// </summary>
      /// <param name="entry">The entry the listing belongs to.</param>
      /// <param name="listing">The listing to buy.</param>
      public BuyJob(ListingEntry entry, ResolvedListing listing)
      {
        this.Entry = entry;
        this.Listing = listing;
      }

      /// <summary>Gets the entry the listing belongs to.</summary>
      public ListingEntry Entry { get; }

      /// <summary>Gets the listing to buy.</summary>
      public ResolvedListing Listing { get; }

      /// <summary>Gets the world to buy on.</summary>
      public string World => this.Listing.World;

      /// <summary>Gets the stack size the listing has to have.</summary>
      public long Quantity => this.Listing.Quantity;

      /// <summary>Gets a value indicating whether the listing has to be high quality.</summary>
      public bool Hq => this.Listing.Hq;

      /// <summary>Gets the highest price per unit that may be paid.</summary>
      public double Price => this.Listing.Price;
    }
  }
}
