// <copyright file="MarketBoardContext.cs" company="MTVirux">
// Copyright (c) MTVirux. All rights reserved.
// </copyright>

namespace MarketTerror.GUI
{
  using System;
  using System.Collections.Generic;
  using System.Linq;
  using Dalamud.Bindings.ImGui;
  using Dalamud.Interface.ManagedFontAtlas;
  using Lumina.Excel.Sheets;
  using MarketTerror.GUI.Theme;
  using MarketTerror.Helpers;
  using MarketTerror.Models;
  using MarketTerror.Models.ShoppingList;
  using MarketTerror.Models.Universalis;
  using MarketTerror.Services;

  /// <summary>
  /// The state and services shared by every component of the market board window.
  /// </summary>
  /// <remarks>
  /// Components talk to each other only through this object; none of them holds a reference to another.
  /// </remarks>
  public sealed class MarketBoardContext : IDisposable
  {
    /// <summary>
    /// The equip level the maximum equip level filter starts at and resets to.
    /// </summary>
    public const int DefaultMaxLevel = 100;

    /// <summary>
    /// The item level the maximum item level filter starts at and resets to.
    /// </summary>
    public const int DefaultMaxItemLevel = 999;

    /// <summary>
    /// What the box that names a new list is registered under.
    /// </summary>
    private const string NewListPopupId = "New list##newItemList";

    // An item loaded from stored state, waiting for the world selection to resolve before it can be queried.
    private uint? pendingSelectedItem;

    // The item the new list box was opened for, or 0 when it was opened without one.
    private uint pendingListItem;

    private bool newListRequested;

    private string newListName = ItemListStore.DefaultName;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarketBoardContext"/> class.
    /// </summary>
    /// <param name="services">The services shared by every board.</param>
    /// <param name="worlds">This board's world selection.</param>
    public MarketBoardContext(BoardServices services, WorldSelection worlds)
    {
      this.Services = services ?? throw new ArgumentNullException(nameof(services));
      this.Worlds = worlds ?? throw new ArgumentNullException(nameof(worlds));

      this.MarketData = new MarketDataView(services.Plugin, services.MarketDataCache, services.ApiStatus);
      this.CatalogView = new CatalogView(services.Catalog, services.Plugin.Log);
      this.Integrations = new IntegrationStatus(services.Plugin, services.ApiStatus);
    }

    /// <summary>
    /// Gets the services shared by every board.
    /// </summary>
    public BoardServices Services { get; }

    /// <summary>
    /// Gets the plugin instance.
    /// </summary>
    public MarketTerrorPlugin Plugin => this.Services.Plugin;

    /// <summary>
    /// Gets the plugin configuration.
    /// </summary>
    public MarketTerrorConfig Config => this.Plugin.Config;

    /// <summary>
    /// Gets the Terror skin.
    /// </summary>
    public TerrorTheme Theme => this.Services.Theme;

    /// <summary>
    /// Gets the item catalogue.
    /// </summary>
    public ItemCatalog Catalog => this.Services.Catalog;

    /// <summary>
    /// Gets this board's filtered view of the catalogue.
    /// </summary>
    public CatalogView CatalogView { get; }

    /// <summary>
    /// Gets this board's market data view.
    /// </summary>
    public MarketDataView MarketData { get; }

    /// <summary>
    /// Gets the world selection.
    /// </summary>
    public WorldSelection Worlds { get; }

    /// <summary>
    /// Gets the state of the optional plugins and services, and their dismissed warnings.
    /// </summary>
    public IntegrationStatus Integrations { get; }

    /// <summary>
    /// Gets the 1.5x font used for headings.
    /// </summary>
    public IFontHandle TitleFont => this.Services.TitleFont;

    /// <summary>
    /// Gets or sets the current search string.
    /// </summary>
    public string SearchString { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the selected item.
    /// </summary>
    public Item? SelectedItem { get; set; }

    /// <summary>
    /// Gets or sets the class job filter, or null for all classes.
    /// </summary>
    public ClassJob? SelectedClassJob { get; set; }

    /// <summary>
    /// Gets the item search categories the item list is limited to, or an empty set for every category.
    /// </summary>
    public HashSet<uint> SelectedCategories { get; } = new HashSet<uint>();

    /// <summary>
    /// Gets the item rarities the item list is limited to, or an empty set for every rarity.
    /// </summary>
    public HashSet<byte> SelectedRarities { get; } = new HashSet<byte>();

    /// <summary>
    /// Gets or sets a value indicating whether the item list is limited to the recently viewed items.
    /// </summary>
    public bool SearchHistory { get; set; }

    /// <summary>
    /// Gets the ids of the user's lists the item list is limited to, or an empty set for no list.
    /// </summary>
    /// <remarks>Combines with <see cref="SearchHistory"/>: an item on any picked source is kept.</remarks>
    public HashSet<Guid> SearchLists { get; } = new HashSet<Guid>();

    /// <summary>
    /// Gets or sets the minimum equip level filter.
    /// </summary>
    public int MinLevel { get; set; }

    /// <summary>
    /// Gets or sets the maximum equip level filter.
    /// </summary>
    public int MaxLevel { get; set; } = DefaultMaxLevel;

    /// <summary>
    /// Gets or sets the minimum item level filter.
    /// </summary>
    public int MinItemLevel { get; set; }

    /// <summary>
    /// Gets or sets the maximum item level filter.
    /// </summary>
    public int MaxItemLevel { get; set; } = DefaultMaxItemLevel;

    /// <summary>
    /// Gets or sets the unlock state the item list is limited to, or null for every item.
    /// </summary>
    public bool? UnlockFilter { get; set; }

    /// <summary>
    /// Gets a value indicating whether the unlock state can be read for the current character.
    /// </summary>
    public bool CanReadUnlockState => this.Plugin.ClientState.IsLoggedIn;

    /// <summary>
    /// Gets a value indicating whether the game can be sent to a Market Board, which needs a character logged in.
    /// </summary>
    public bool CanTravel => this.Plugin.ClientState.IsLoggedIn;

    /// <summary>
    /// Gets the indices of the highlighted listings, over the price-sorted listings the table draws.
    /// </summary>
    /// <remarks>
    /// The indices are positional, so they only mean anything while the listings behind them stay put.
    /// The table clears them whenever the listings it is drawing change.
    /// </remarks>
    public HashSet<int> SelectedListings { get; } = new HashSet<int>();

    /// <summary>
    /// Gets or sets the index of the highlighted history entry.
    /// </summary>
    public int SelectedHistory { get; set; } = -1;

    /// <summary>
    /// Gets or sets the index of the open stats section, or -1 when they are all closed.
    /// </summary>
    public int OpenStatsSection { get; set; } = -1;

    /// <summary>
    /// Gets or sets the list shown by the item panel.
    /// </summary>
    public ItemListTab ItemListTab { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the advanced search options are shown.
    /// </summary>
    public bool AdvancedSearchOpen { get; set; }

    /// <summary>
    /// Gets a value indicating whether any advanced search filter is set to something other than its default.
    /// </summary>
    public bool HasActiveFilters =>
      this.HasSearchSource
      || this.SelectedCategories.Count > 0
      || this.SelectedRarities.Count > 0
      || this.SelectedClassJob != null
      || (this.CanReadUnlockState && this.UnlockFilter != null)
      || this.MinLevel != 0
      || this.MaxLevel != DefaultMaxLevel
      || this.MinItemLevel != 0
      || this.MaxItemLevel != DefaultMaxItemLevel;

    /// <summary>
    /// Gets a value indicating whether the item list is limited to the recently viewed items or to a list
    /// the user still has.
    /// </summary>
    /// <remarks>A list that has since been deleted stops counting rather than emptying the results.</remarks>
    public bool HasSearchSource =>
      this.SearchHistory
      || (this.SearchLists.Count > 0 && this.Plugin.ItemLists.Any(l => this.SearchLists.Contains(l.Id)));

    /// <summary>
    /// Stops this board's in-flight market data fetch.
    /// </summary>
    public void Dispose()
    {
      this.MarketData.Dispose();
    }

    /// <summary>
    /// Copies this board's state into a stored entry.
    /// </summary>
    /// <param name="state">The entry to write.</param>
    public void SaveTo(DetachedBoardState state)
    {
      ArgumentNullException.ThrowIfNull(state);

      state.SearchString = this.SearchString;
      state.SelectedItem = this.SelectedItem?.RowId ?? this.pendingSelectedItem ?? 0;
      state.AdvancedSearchOpen = this.AdvancedSearchOpen;
      state.SelectedClassJob = this.SelectedClassJob?.RowId;
      state.MinLevel = this.MinLevel;
      state.MaxLevel = this.MaxLevel;
      state.MinItemLevel = this.MinItemLevel;
      state.MaxItemLevel = this.MaxItemLevel;
      state.UnlockFilter = this.UnlockFilter;
      state.SearchHistory = this.SearchHistory;

      state.SearchLists.Clear();
      state.SearchLists.AddRange(this.SearchLists);

      state.SelectedCategories.Clear();
      state.SelectedCategories.AddRange(this.SelectedCategories);
      state.SelectedRarities.Clear();
      state.SelectedRarities.AddRange(this.SelectedRarities);
    }

    /// <summary>
    /// Restores this board's state from a stored entry.
    /// </summary>
    /// <param name="state">The entry to read.</param>
    public void LoadFrom(DetachedBoardState state)
    {
      ArgumentNullException.ThrowIfNull(state);

      this.SearchString = state.SearchString;
      this.AdvancedSearchOpen = state.AdvancedSearchOpen;
      this.MinLevel = state.MinLevel;
      this.MaxLevel = state.MaxLevel;
      this.MinItemLevel = state.MinItemLevel;
      this.MaxItemLevel = state.MaxItemLevel;
      this.UnlockFilter = state.UnlockFilter;
      this.SearchHistory = state.SearchHistory;

      this.SearchLists.Clear();
      foreach (var listId in state.SearchLists)
      {
        this.SearchLists.Add(listId);
      }

      this.SelectedCategories.Clear();
      foreach (var category in state.SelectedCategories)
      {
        this.SelectedCategories.Add(category);
      }

      this.SelectedRarities.Clear();
      foreach (var rarity in state.SelectedRarities)
      {
        this.SelectedRarities.Add(rarity);
      }

      this.SelectedClassJob = null;

      if (state.SelectedClassJob is { } jobId)
      {
        foreach (var job in this.Catalog.ClassJobs)
        {
          if (job.RowId == jobId)
          {
            this.SelectedClassJob = job;
            break;
          }
        }
      }

      // A stored item that is no longer marketable just loads as nothing selected. The world
      // selection has not resolved yet this early, so the actual selection is deferred.
      this.pendingSelectedItem = null;

      if (state.SelectedItem != 0 && this.Catalog.Contains(state.SelectedItem))
      {
        this.pendingSelectedItem = state.SelectedItem;
      }
    }

    /// <summary>
    /// Applies a selection loaded from stored state, once the world selection has resolved.
    /// </summary>
    /// <remarks>Does nothing until called again on a later frame if the world is not resolved yet.</remarks>
    public void ApplyPendingSelection()
    {
      if (this.pendingSelectedItem is not { } itemId || !this.Worlds.HasSelection)
      {
        return;
      }

      this.pendingSelectedItem = null;
      this.SelectItem(itemId, true);
    }

    /// <summary>
    /// Builds the item filter matching the current advanced search settings.
    /// </summary>
    /// <param name="searchString">The item name fragment to search for.</param>
    /// <returns>The filter to hand to the catalogue.</returns>
    public ItemFilter BuildFilter(string searchString)
    {
      return new ItemFilter(
        searchString,
        this.SelectedCategories,
        this.SelectedRarities,
        this.MinLevel,
        this.MaxLevel,
        this.MinItemLevel,
        this.MaxItemLevel,
        this.SelectedClassJob,
        this.CanReadUnlockState ? this.UnlockFilter : null,
        item => ItemUnlock.Read(this.Plugin.PlayerState, item),
        this.BuildSearchSource());
    }

    /// <summary>
    /// Resets every advanced search filter to its default.
    /// </summary>
    public void ResetFilters()
    {
      this.SearchHistory = false;
      this.SearchLists.Clear();
      this.SelectedCategories.Clear();
      this.SelectedRarities.Clear();
      this.SelectedClassJob = null;
      this.UnlockFilter = null;
      this.MinLevel = 0;
      this.MaxLevel = DefaultMaxLevel;
      this.MinItemLevel = 0;
      this.MaxItemLevel = DefaultMaxItemLevel;
    }

    /// <summary>
    /// Selects an item, refreshes its market data and records it in the search history.
    /// </summary>
    /// <param name="itemId">The item row id.</param>
    /// <param name="noHistory">True to leave the search history untouched.</param>
    public void SelectItem(uint itemId, bool noHistory = false)
    {
      this.pendingSelectedItem = null;
      this.SelectedItem = this.Catalog.GetItem(itemId);

      this.RefreshMarketData();

      var configChanged = false;

      if (!noHistory)
      {
        this.Config.History.RemoveAll(i => i == itemId);
        this.Config.History.Insert(0, itemId);
        if (this.Config.History.Count > 100)
        {
          this.Config.History.RemoveRange(100, this.Config.History.Count - 100);
        }

        configChanged = true;
      }

#if DEBUG
      if (this.Config.LastOpenedItem != itemId)
      {
        this.Config.LastOpenedItem = itemId;
        configChanged = true;
      }
#endif

      if (configChanged)
      {
        this.Plugin.PluginInterface.SavePluginConfig(this.Config);
      }
    }

    /// <summary>
    /// Drops the cached market data and refetches the selected item.
    /// </summary>
    /// <remarks>
    /// The cache is shared, so this empties it for every board. It is meant for the settings that
    /// change what a response is made of; moving a board to another place only needs a refetch.
    /// </remarks>
    public void ResetMarketData()
    {
      this.MarketData.ClearCache();
      this.RefreshMarketData();
    }

    /// <summary>
    /// Refetches the market data for the selected item, if there is one.
    /// </summary>
    public void RefreshMarketData()
    {
      if (!this.SelectedItem.HasValue)
      {
        return;
      }

      this.MarketData.Refresh(this.SelectedItem.Value, this.Worlds.QueryTargets);
    }

    /// <summary>
    /// Adds an entry buying the cheapest listing of an item to the shopping list.
    /// </summary>
    /// <param name="item">The item to add.</param>
    /// <returns>True when a new entry was made, false when one was already there or no market is picked.</returns>
    /// <remarks>
    /// The entry is filed under the buy list's own scope and carries no price of its own; the next
    /// refresh is what tells it which listing it buys.
    /// </remarks>
    public bool TryAddCheapestToShoppingList(Item item)
    {
      var picker = this.Plugin.ShoppingListScope;

      if (!picker.HasSelection)
      {
        return false;
      }

      this.Plugin.ShoppingList.AddLowest(item, picker.ToListingScope(), out var added);

      if (!added)
      {
        // Nothing was added, so nothing would bring the window back on its own. Showing it is what
        // points at the entry that was already there instead of the click going nowhere.
        this.Plugin.ShowShoppingList();
      }

      return added;
    }

    /// <summary>
    /// Adds listings of one item to the shopping list, kept as they are instead of being chosen again.
    /// </summary>
    /// <param name="item">The item the listings belong to.</param>
    /// <param name="listings">The listings to add.</param>
    /// <remarks>A listing on a mannequin is passed over, since no kind of entry ever buys one.</remarks>
    public void AddListingsToShoppingList(Item item, IEnumerable<MarketDataListing> listings)
    {
      ArgumentNullException.ThrowIfNull(listings);

      var picker = this.Plugin.ShoppingListScope;

      if (!picker.HasSelection)
      {
        return;
      }

      var scope = picker.ToListingScope();

      // Single-world Universalis queries don't populate per-listing WorldName, so fall back to the selected world.
      var fallbackWorld = this.Worlds.IsMultiWorld ? string.Empty : this.Worlds.QueryTarget;
      var withTax = !this.Config.NoGilSalesTax;

      foreach (var listing in listings)
      {
        var resolved = ResolvedListing.FromListing(listing, withTax, fallbackWorld);

        if (resolved.OnMannequin)
        {
          continue;
        }

        this.Plugin.ShoppingList.AddDirect(item, scope, resolved);
      }
    }

    /// <summary>
    /// Goes to a world's Market Board and, when enabled, searches an item on the board that ends up open.
    /// </summary>
    /// <param name="worldName">The world to go to, or an empty string when it is unknown.</param>
    /// <param name="item">The item to search for, or null to only travel.</param>
    /// <param name="allowTravel">False to stay put and only fill a board that is already open.</param>
    public void GoToMarketBoard(string worldName, Item? item, bool allowTravel)
    {
      this.GoToMarketBoard(worldName, item, allowTravel, false, null);
    }

    /// <summary>
    /// Goes to a world's Market Board and opens an item's listings so they can be bought.
    /// </summary>
    /// <param name="worldName">The world to go to.</param>
    /// <param name="item">The item whose listings are wanted.</param>
    /// <param name="onSearchFinished">Called with true once the listings are open, false when they never opened.</param>
    /// <remarks>The search and the result opening are forced on, since a buy is useless without the listings.</remarks>
    public void GoToMarketBoardForBuy(string worldName, Item item, Action<bool> onSearchFinished)
    {
      ArgumentNullException.ThrowIfNull(onSearchFinished);

      this.GoToMarketBoard(worldName, item, true, true, onSearchFinished);
    }

    /// <summary>
    /// Opens an item's listings again on the Market Board that is already open in front of the player,
    /// without travelling or searching for the item a second time.
    /// </summary>
    /// <param name="worldName">The world the listings have to be on.</param>
    /// <param name="item">The item whose listings are wanted.</param>
    /// <param name="onSearchFinished">Called with true once the listings are open, false when they never opened.</param>
    /// <returns>True when the open board was used, false when the caller has to travel and search instead.</returns>
    public bool TryReopenListingsForBuy(string worldName, Item item, Action<bool> onSearchFinished)
    {
      ArgumentNullException.ThrowIfNull(onSearchFinished);

      var plugin = this.Plugin;

      if (!plugin.ClientState.IsLoggedIn || string.IsNullOrEmpty(worldName))
      {
        return false;
      }

      var currentWorld = PlayerWorld.CurrentName(plugin.PlayerState);

      if (!string.Equals(worldName, currentWorld, StringComparison.OrdinalIgnoreCase))
      {
        return false;
      }

      return plugin.AutoSearch.TryOpenKeptResult(item.Name.ExtractText(), item.RowId, onSearchFinished);
    }

    /// <summary>
    /// Draws the submenu that puts an item on the user's lists, or takes it off them.
    /// </summary>
    /// <param name="itemId">The row id of the item the menu belongs to.</param>
    /// <remarks>Call from inside an already open popup or menu.</remarks>
    public void DrawListsMenu(uint itemId)
    {
      if (!ImGui.BeginMenu("Lists"))
      {
        return;
      }

      var store = this.Plugin.ItemLists;

      foreach (var list in store)
      {
        var on = list.ItemIds.Contains(itemId);

        if (ImGui.MenuItem($"{list.Name}##listsMenu{list.Id}", string.Empty, on))
        {
          if (on)
          {
            store.Remove(list, itemId);
          }
          else
          {
            store.Add(list, itemId);
          }
        }
      }

      if (store.Count > 0)
      {
        ImGui.Separator();
      }

      if (ImGui.MenuItem("New list..."))
      {
        this.pendingListItem = itemId;
        this.newListName = ItemListStore.DefaultName;
        this.newListRequested = true;
      }

      ImGui.EndMenu();
    }

    /// <summary>
    /// Draws the box that names a new list, when one has been asked for.
    /// </summary>
    /// <remarks>
    /// Call once a frame outside any popup. The menu entry only raises a flag, because opening a
    /// popup from a menu that is closing in the same frame does not take.
    /// </remarks>
    public void DrawNewListModal()
    {
      if (this.newListRequested)
      {
        ImGui.OpenPopup(NewListPopupId);
        this.newListRequested = false;
      }

      if (!ImGui.BeginPopupModal(NewListPopupId, ImGuiWindowFlags.AlwaysAutoResize))
      {
        return;
      }

      ModalDim.Mark();

      ImGui.SetNextItemWidth(220 * ImGui.GetIO().FontGlobalScale);

      var name = this.newListName;
      var committed = ImGui.InputText("##newItemListName", ref name, 64, ImGuiInputTextFlags.EnterReturnsTrue);
      this.newListName = name;

      var valid = !string.IsNullOrWhiteSpace(this.newListName);

      ImGui.BeginDisabled(!valid);
      var create = ImGui.Button("Create");
      ImGui.EndDisabled();

      ImGui.SameLine();

      if (ImGui.Button("Cancel"))
      {
        this.pendingListItem = 0;
        ImGui.CloseCurrentPopup();
      }
      else if (valid && (create || committed))
      {
        var list = this.Plugin.ItemLists.Create(this.newListName);

        if (this.pendingListItem != 0)
        {
          this.Plugin.ItemLists.Add(list, this.pendingListItem);
        }

        this.pendingListItem = 0;
        ImGui.CloseCurrentPopup();
      }

      ImGui.EndPopup();
    }

    /// <summary>
    /// Copies text to the clipboard and, when enabled, announces it in chat.
    /// </summary>
    /// <param name="text">The text to copy.</param>
    public void CopyToClipboard(string text)
    {
      ImGui.LogToClipboard();
      ImGui.LogText(text);
      ImGui.LogFinish();

      try
      {
        if (this.Config.ClipboardNotificationsEnabled)
        {
          this.Plugin.NotifyClipboardCopied(text);
        }
      }
      catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
      {
        this.Plugin.Log.Warning($"Failed to notify clipboard copied: {ex.Message}");
      }
    }

    /// <summary>
    /// Collects the row ids of every item on the picked search sources.
    /// </summary>
    /// <returns>The ids the search is limited to, or null when no source is picked.</returns>
    private HashSet<uint>? BuildSearchSource()
    {
      if (!this.HasSearchSource)
      {
        return null;
      }

      var ids = new HashSet<uint>();

      if (this.SearchHistory)
      {
        ids.UnionWith(this.Config.History);
      }

      foreach (var list in this.Plugin.ItemLists)
      {
        if (this.SearchLists.Contains(list.Id))
        {
          ids.UnionWith(list.ItemIds);
        }
      }

      return ids;
    }

    /// <summary>
    /// Travels to a world's Market Board and hands the item over to the auto-search.
    /// </summary>
    /// <param name="worldName">The world to go to, or an empty string when it is unknown.</param>
    /// <param name="item">The item to search for, or null to only travel.</param>
    /// <param name="allowTravel">False to stay put and only fill a board that is already open.</param>
    /// <param name="force">True to search and open the result regardless of the auto-search settings.</param>
    /// <param name="onFinished">Called exactly once with how the auto-search ended, or null when nobody is waiting.</param>
    private void GoToMarketBoard(string worldName, Item? item, bool allowTravel, bool force, Action<bool>? onFinished)
    {
      var plugin = this.Plugin;

      // Nothing here works from the main menu: there is no board to open and no character to travel with.
      if (!plugin.ClientState.IsLoggedIn)
      {
        plugin.Log.Debug("Market board trip ignored: no character is logged in.");
        onFinished?.Invoke(false);
        return;
      }

      var travelEnabled = allowTravel && !string.IsNullOrEmpty(worldName);
      var currentWorld = PlayerWorld.CurrentName(plugin.PlayerState);
      var sameWorld = currentWorld.Length > 0
        && string.Equals(worldName, currentWorld, StringComparison.OrdinalIgnoreCase);

      // Skip travel when we're already at a Market Board in that world.
      var alreadyAtMarketBoard = sameWorld && plugin.GameGui.GetAddonByName("ItemSearch") != nint.Zero;

      // Right world already, and a board within reach: open that one instead of travelling.
      var openedLocalBoard = travelEnabled && sameWorld && !alreadyAtMarketBoard
        && MarketBoardInteraction.TryInteractWithNearbyBoard(plugin.ObjectTable, plugin.DataManager, plugin.Log);

      plugin.Log.Debug($"Market board travel: world \"{worldName}\", sameWorld {sameWorld}, boardOpen {alreadyAtMarketBoard}, usedLocalBoard {openedLocalBoard}");

      var traveled = false;

      if (travelEnabled && !alreadyAtMarketBoard && !openedLocalBoard)
      {
        // A trip Lifestream cannot make has been explained in chat. Searching the board of the world the
        // character is on instead would put another world's listings in front of a buy.
        if (!plugin.LifestreamTravel.TravelToMarketBoard(worldName))
        {
          onFinished?.Invoke(false);
          return;
        }

        traveled = true;
      }

      // Auto-search: queue for after the travel, or fill the open Market Board immediately.
      if ((force || this.Config.AutoSearchOnMarketBoard) && item.HasValue)
      {
        var autoSearchName = item.Value.Name.ExtractText();
        var autoSearchId = item.Value.RowId;

        if (traveled && plugin.IsLifestreamAvailable)
        {
          plugin.AutoSearch.Arm(autoSearchName, autoSearchId, onFinished, force);
        }
        else if (openedLocalBoard)
        {
          plugin.AutoSearch.ArmForLocalBoard(autoSearchName, autoSearchId, onFinished, force);
        }
        else
        {
          plugin.AutoSearch.TryFillNow(autoSearchName, autoSearchId, onFinished, force);
        }

        return;
      }

      onFinished?.Invoke(false);
    }
  }
}
