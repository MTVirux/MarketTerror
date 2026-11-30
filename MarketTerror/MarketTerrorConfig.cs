// <copyright file="MarketTerrorConfig.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror
{
  using System.Collections.Generic;
  using System.Diagnostics.CodeAnalysis;
  using Dalamud.Configuration;
  using MarketTerror.Models;
  using MarketTerror.Models.ItemLists;
  using MarketTerror.Models.ShoppingList;

  /// <summary>
  /// Configuration for MarketTerrorPlugin.
  /// </summary>
  public class MarketTerrorConfig : IPluginConfiguration
  {
    /// <summary>
    /// The number of ms an item is cached for before it is fetched again.
    /// </summary>
    public const int DefaultItemRefreshTimeout = 2000;

    /// <summary>
    /// The version this build writes.
    /// </summary>
    public const int CurrentVersion = 5;

    /// <summary>
    /// Gets or sets the version of the config file.
    /// </summary>
    public int Version { get; set; } = CurrentVersion;

    /// <summary>
    /// Gets or sets a value indicating whether the windows may be anchored on a world other than the current one.
    /// </summary>
    /// <remarks>When off the world pickers are hidden and both windows follow the character's world.</remarks>
    public bool WorldOverridesEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the world the market board window prices around, empty until one is resolved.
    /// </summary>
    public string MarketBoardScopeWorld { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets how wide the market board window prices around <see cref="MarketBoardScopeWorld"/>.
    /// </summary>
    public MarketScope MarketBoardScope { get; set; } = MarketScope.World;

    /// <summary>
    /// Gets or sets a value indicating whether cross data center was selected.
    /// </summary>
    /// <remarks>Replaced by <see cref="MarketBoardScope"/>; only read while migrating an older config.</remarks>
    public bool CrossDataCenter { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether cross world was selected.
    /// </summary>
    /// <remarks>Replaced by <see cref="MarketBoardScope"/>; only read while migrating an older config.</remarks>
    public bool CrossWorld { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether 'Watch for hovered item' is enabled.
    /// </summary>
    public bool WatchForHovered { get; set; } = true;

    /// <summary>
    /// Gets the list of previously viewed items.
    /// </summary>
    [SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "RemoveAll and RemoveRange required")]
    public List<uint> History { get; } = new List<uint>();

    /// <summary>
    /// Gets or sets a value indicating whether the 'Search with Market Board Plugin' is added to game context menus.
    /// </summary>
    public bool ContextMenuIntegration { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether 'PriceIconShown' is enabled.
    /// </summary>
    public bool PriceIconShown { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether 'NoGilSalesTax' is enabled.
    /// </summary>
    public bool NoGilSalesTax { get; set; }

    /// <summary>
    ///  Gets or sets a value indicating the number of ms an item can be cached.
    /// </summary>
    public int ItemRefreshTimeout { get; set; } = DefaultItemRefreshTimeout;

    /// <summary>
    ///  Gets or sets the share of the Market Data tab given to the current listings, the rest going to recent history.
    /// </summary>
    public float MarketDataSplitRatio { get; set; } = 0.5f;

    /// <summary>
    ///  Gets or sets a value indicating whether the current listings table is hidden.
    /// </summary>
    public bool CurrentListingsCollapsed { get; set; }

    /// <summary>
    ///  Gets or sets a value indicating whether the sales history table is hidden.
    /// </summary>
    public bool SalesHistoryCollapsed { get; set; }

    /// <summary>
    ///  Gets or sets the unscaled width of the search and item list column.
    /// </summary>
    public float ItemListColumnWidth { get; set; } = 267.0f;

    /// <summary>
    /// Gets the favorite items.
    /// </summary>
    /// <remarks>Replaced by <see cref="ItemLists"/>; only read while migrating an older config.</remarks>
    public ICollection<uint> Favorites { get; } = new List<uint>();

    /// <summary>
    /// Gets the item lists the user has made, in the order they are shown.
    /// </summary>
    [SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Rewritten wholesale whenever a list changes")]
    public List<ItemList> ItemLists { get; } = new List<ItemList>();

    /// <summary>
    /// Gets or sets a value indicating whether copying the shopping list includes the item names.
    /// </summary>
    public bool ShoppingListCopyName { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether copying the shopping list includes the prices.
    /// </summary>
    public bool ShoppingListCopyPrice { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether copying the shopping list includes the worlds.
    /// </summary>
    public bool ShoppingListCopyWorld { get; set; } = true;

    /// <summary>
    /// Gets or sets the world the shopping list shops from, or an empty string to follow the character's current world.
    /// </summary>
    public string ShoppingListScopeWorld { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets how wide the shopping list prices around <see cref="ShoppingListScopeWorld"/>.
    /// </summary>
    public MarketScope ShoppingListScopeLevel { get; set; } = MarketScope.DataCentre;

    /// <summary>
    /// Gets or sets what the shopping list tree groups by at its top level.
    /// </summary>
    public ShoppingListGrouping ShoppingListGrouping { get; set; } = ShoppingListGrouping.ItemFirst;

    /// <summary>
    /// Gets or sets what the last finished pricing job did, or null while none has run.
    /// </summary>
    public QueryStats? ShoppingListLastQuery { get; set; }

    /// <summary>
    /// Gets the saved shopping list entries, so they survive a plugin reload.
    /// </summary>
    [SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Rewritten wholesale whenever the shopping list changes")]
    public List<StoredEntry> ShoppingList { get; } = new List<StoredEntry>();

    /// <summary>
    /// Gets or sets the number of listings to retrieve.
    /// </summary>
    public int ListingCount { get; set; } = 50;

    /// <summary>
    /// Gets or sets the number of historical entries to retrieve.
    /// </summary>
    public int HistoryCount { get; set; } = 50;

    /// <summary>
    /// Gets or sets a value indicating whether clipboard notifications are enabled.
    /// </summary>
    public bool ClipboardNotificationsEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether clicking a listing copies the item name to the clipboard.
    /// </summary>
    public bool CopyItemNameOnListingClick { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether clicking on a listing automatically teleports to that world (requires Lifestream plugin).
    /// </summary>
    public bool AutoTeleportToWorld { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the Market Board search is automatically filled and run after auto-teleporting to a listing's world (requires Lifestream plugin).
    /// </summary>
    public bool AutoSearchOnMarketBoard { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the matching result is automatically opened once the Market Board auto-search returns.
    /// </summary>
    public bool AutoOpenSearchResult { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the shopping list may buy items from the Market Board.
    /// </summary>
    public bool ShoppingListBuyEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether an item's listings and sales history are opened again once buying it is done, so both are uploaded without the bought listing.
    /// </summary>
    public bool RefreshListingsAfterBuy { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether other plugins may make the plugin buy off the Market Board through its IPC. Needs <see cref="ShoppingListBuyEnabled"/> as well.
    /// </summary>
    public bool IpcBuyEnabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether buying skips items this character has already unlocked.
    /// </summary>
    public bool SkipUnlockedWhenBuying { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the main window should open on plugin start in debug builds.
    /// </summary>
    public bool OpenOnStart { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the item that was open last is reselected on plugin start in debug builds.
    /// </summary>
    public bool RememberLastItem { get; set; } = true;

    /// <summary>
    /// Gets or sets the row id of the item that was selected last, or 0 when there is none.
    /// </summary>
    /// <remarks>Only written by debug builds.</remarks>
    public uint LastOpenedItem { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the Terror skin is applied to the plugin's windows.
    /// </summary>
    public bool TerrorSkinEnabled { get; set; } = true;

    /// <summary>
    /// Gets the names of the integrations whose warnings the user has dismissed.
    /// </summary>
    /// <remarks>A name is dropped as soon as its integration works again, so a later failure warns afresh.</remarks>
    public ICollection<string> DismissedIntegrationWarnings { get; } = new List<string>();

    /// <summary>
    /// Gets the Terror skin colours that have been changed from their defaults, keyed by colour name.
    /// </summary>
    /// <remarks>Colours left at their default are not stored, so shipped defaults can change freely.</remarks>
    public Dictionary<string, uint> ThemeOverrides { get; } = new Dictionary<string, uint>();

    /// <summary>
    /// Gets the item list windows that were detached from the main window, one entry each.
    /// </summary>
    [SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Rewritten wholesale whenever a window is detached or docked")]
    public List<DetachedBoardState> DetachedBoards { get; } = new List<DetachedBoardState>();
  }
}
