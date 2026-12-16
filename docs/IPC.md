# Market Terror IPC

Other Dalamud plugins can make Market Terror buy off the Market Board through IPC, unattended. The
plugin does the work a buy run from the buy list does: it travels to each listing's world, opens
the Market Board, buys the listing and checks the price on the confirm dialog.

Every request acts on whichever character is logged in when it starts. Market Terror never logs in
or switches characters - that is the caller's job. Check `CanReach` before sending a request, and
before relogging wait until `IsRunning` returns false (or `Cancel` and wait for `RequestFinished`).

## Enabling it

IPC buying is off by default. In the settings window, under "Teleport / Integration", switch on:

1. "Buy from the shopping list" (it sits under "Auto-search item on Market Board", which has to be on
   for it to be changed).
2. "Let other plugins buy", in the same group, below "Refresh listings after buying".

`IsEnabled` returns true only when both are on. Every request is rejected while either is off.

## Endpoints

All names are exact. Funcs are called with `InvokeFunc`, events are received with `Subscribe`.

| Name | Kind | Signature | What it does |
|---|---|---|---|
| `MarketTerror.ApiVersion` | func | `() -> int` | The IPC version, currently `1`. |
| `MarketTerror.IsEnabled` | func | `() -> bool` | Whether IPC buying is switched on. |
| `MarketTerror.CanReach` | func | `(string scope) -> string` | `""` when the current character can buy in the scope, else the reason. |
| `MarketTerror.BuyListing` | func | `(uint itemId, string world, bool hq, int quantity, long maxUnitPrice) -> (int RequestId, string Error)` | Queues a request for one listing. |
| `MarketTerror.BuyListings` | func | `(string listingsJson, long maxTotalSpend) -> (int RequestId, string Error)` | Queues a request for a batch of listings. |
| `MarketTerror.BuyItems` | func | `(uint[] itemIds, string scope, int quality, long maxUnitPrice, long maxTotalSpend) -> (int RequestId, string Error)` | Queues a request to buy every listing of some items in a scope under a price. |
| `MarketTerror.Cancel` | func | `(int requestId) -> bool` | Cancels a request; `0` cancels every IPC request. True when something was cancelled. |
| `MarketTerror.IsRunning` | func | `() -> bool` | Whether an IPC request is queued or running. |
| `MarketTerror.GetStatus` | func | `() -> string` | JSON status, see below. |
| `MarketTerror.GetResult` | func | `(int requestId) -> string` | JSON report of a request, `""` when the id is unknown. |
| `MarketTerror.ListingBought` | event | `(int requestId, uint itemId, bool hq, int quantity, string world, long totalPaid)` | The server confirmed a purchase. `hq` and `quantity` are what was bought. |
| `MarketTerror.ListingFailed` | event | `(int requestId, uint itemId, string world, string reason)` | A listing could not be bought, was skipped for the spend cap, was never tried because the request stopped, or was confirmed without the server ever answering (see `Unconfirmed` below). |
| `MarketTerror.RequestFinished` | event | `(int requestId, string state)` | A request finished: `Completed`, `Cancelled` or `Failed`. |

Every listing a request carries gets exactly one `ListingBought` or `ListingFailed`.

The buy calls return a `(int, string)` tuple:

- accepted: `RequestId > 0` and `Error == ""`.
- rejected: `RequestId == 0` and `Error` says why. A rejected call leaves no record.

Every call runs on the framework thread. A call made from another thread waits for the next
framework tick. Events are raised on the framework thread. The endpoints never throw into the
caller: an unexpected problem comes back as a rejection starting with `internal error:`.

## Requests

### BuyListing

Buys one listing: the item on `world`, HQ (`true`) or NQ (`false`), with exactly `quantity` in the
stack, at or under `maxUnitPrice` per unit, so at most `maxUnitPrice * quantity` in all.

### BuyListings

A JSON array of listings in the same shape as `BuyListing`, plus one `maxTotalSpend` for the whole
batch. Property names are case-insensitive. 1-100 entries, each checked like `BuyListing`.

```json
[
  { "itemId": 5057, "world": "Cerberus", "hq": false, "quantity": 99, "maxUnitPrice": 120 },
  { "itemId": 5057, "world": "Louisoix", "hq": false, "quantity": 20, "maxUnitPrice": 115 }
]
```

The batch is one buy run, so it is bought in travel order: the current world first, then the rest of
its data centre, then the rest of the region, then other regions with Oceania last. Listings the
character cannot reach fail on their own; the request fails only when none are left.

When the game will not let the character visit a world because it is congested, that world is
skipped for the rest of the run: each of its listings fails with `Cerberus is congested, so the run
skipped it`, and the run moves on to the next world.

### BuyItems

"Buy every listing of these items in this scope at or under `maxUnitPrice`, spending at most
`maxTotalSpend`." The items are priced against Universalis first (state `Scanning`), then the
listings found are bought (state `Buying`).

- `itemIds`: 1-100 ids, duplicates collapsed. Each must be sold on the Market Board.
- `scope`: a world, data centre or region, see below.
- `quality`: `0` any, `1` HQ only, `2` NQ only.
- Universalis returns the cheapest 100 listings per item and world, data centre or region, so at most
  100 listings per item are considered.
- Items with nothing to buy end up in the report's `skipped` list with a reason, e.g.
  `nothing listed at or under 120 gil in Europe`. They do not raise `ListingFailed`. An item
  Universalis did not answer for is skipped the same way, with why it could not be priced, e.g.
  `could not be priced: Europe: Universalis is rate limiting requests (HTTP 429); try again in a moment`.
- Settings, reach and the logged in character are checked again once the scan is done, since it can
  take minutes.

Nothing a request does is added to the user's buy list.

### Scopes

A scope is a world, data centre or region name, e.g. `Cerberus`, `Light`, `Europe`, `North-America`.
It is case-insensitive and spaces and hyphens count the same (`north america` is `North-America`).
It is looked up as a world first, then a data centre, then a region. Regions: `Japan`,
`North-America`, `Europe`, `Oceania`.

## Spending and limits

- Every price in the IPC includes the gil sales tax: it is what the character actually pays per unit.
- `maxUnitPrice` applies to every listing: the listing picked on the board is at or under it, and
  the confirm dialog is declined when it asks for more than `maxUnitPrice * quantity`. The game can
  open a different row than the one picked. Once the game has noted which listing the click opened,
  any other one is declined. Before that is known, a different row is only bought when its total fits
  the limit, and the report then shows the stack, quality and price that were really bought.
- A listing only counts as bought once the server confirms the purchase. A purchase that was
  confirmed but never answered within 15 seconds is reported as `Unconfirmed`: it may or may not
  have gone through, and its cost counts against `maxTotalSpend`.
- `maxTotalSpend` is checked before each listing against the most that listing can cost. A listing
  that could take the request over the cap is skipped (`ListingFailed` with
  `skipped so the run stays under its spend cap of N gil`) and the run moves on, so the request stays
  under its cap (the confirm dialog check allows 1 gil for rounding).
- `Cancel` stops after the listing in flight. A purchase that has already been confirmed finishes.
- When a different character logs in while a request runs, the request stops and fails. Travelling
  to another data centre, which logs the same character out and back in, does not count.

| Value | Allowed |
|---|---|
| `maxUnitPrice`, `maxTotalSpend` | 1 - 999,999,999 gil |
| `quantity` | 1 - 9999 |
| `quality` | 0, 1, 2 |
| `itemIds` (BuyItems) | 1 - 100 |
| listings (BuyListings) | 1 - 100 |
| queued requests | 20 |

`itemId` must exist and be sold on the Market Board, and `world` must be a public world. A request
is also rejected when IPC buying is off, no character is logged in, or the scope cannot be reached.

One request runs at a time. Requests queue behind each other, and behind a buy run or price scan the
user started from the UI. When a request starts, Market Terror prints a chat line saying another
plugin asked for a purchase, with the request id, what is bought and the spend cap.

## Reachability

Checked when the call is made and again when the request starts, since the character may have
changed while it was queued.

| Situation | Result |
|---|---|
| No character logged in | `No character is logged in.` |
| Current world cannot be read | Rejected, saying so. |
| Scope is the current world | Reachable. |
| Lifestream not loaded | `Lifestream is not loaded, so this character can only buy on Cerberus.` |
| Target is in the home world's region, or one it can travel to | Reachable. |
| Anything else | `Cerberus is in Europe; characters from there cannot travel to Japan.` |

Every region reaches itself. Besides that:

| Home region | Can also travel to |
|---|---|
| `North-America` | `Europe`, `Oceania` |
| `Europe` | `North-America`, `Oceania` |
| `Japan` | `Oceania` |
| `Oceania` | - |

## States and reports

| State | Meaning |
|---|---|
| `Queued` | Waiting for its turn. |
| `Scanning` | BuyItems only: pricing the items. |
| `Buying` | The buy run is going. |
| `Completed` | Ran to the end. Check `bought`, `failed`, `unconfirmed` and `skipped` - it does not mean everything was bought. |
| `Cancelled` | Cancelled through `Cancel`, by the user in the UI, the price scan was stopped before it finished, or Market Terror was unloaded. |
| `Failed` | Could not run or stopped early (settings switched off, logged out, another character logged in, scope out of reach); `error` says why. |

`RequestFinished` is raised for every request that got an id, including queued ones that were
cancelled and requests still waiting or running when Market Terror is unloaded. `GetResult` keeps
the last 100 finished requests.

`GetStatus`:

```json
{ "enabled": true, "running": true, "queued": 2, "request": { ... } }
```

`request` is the running request's report, or `null`.

`GetResult` (and `GetStatus.request`):

```json
{
  "requestId": 7, "kind": "Items", "state": "Buying", "error": "",
  "scope": "Europe", "maxUnitPrice": 120, "maxTotalSpend": 1000000, "spent": 23456,
  "done": 3, "total": 10, "currentItem": "Iron Ingot",
  "bought": 2, "failed": 1, "unconfirmed": 0,
  "listings": [
    { "itemId": 5057, "itemName": "Iron Ingot", "world": "Cerberus", "hq": false,
      "quantity": 99, "maxUnitPrice": 118.75, "state": "Bought", "unitPrice": 118.75,
      "totalPaid": 11756, "reason": "" }
  ],
  "skipped": [ { "itemId": 5058, "itemName": "Steel Ingot", "reason": "nothing listed at or under 120 gil in Europe" } ]
}
```

- `kind`: `Listing`, `Listings` or `Items`. `scope` is `""` for the listing kinds.
- `done`, `total` and `currentItem` show the buy run's progress while the request is buying.
- Listing `state`: `Pending`, `Bought`, `Failed` or `Unconfirmed`. Once bought, `quantity` and `hq`
  are what was actually bought. An `Unconfirmed` listing carries the price and total it would have
  cost, which are counted in `spent`. Listings the run never got to are marked failed with
  `the run stopped before this listing was tried`.
- Requests to the Market Board are spaced out to keep to its throttle. When the board refuses to send
  listings ("Please wait and try again"), the run waits and asks again, 5 seconds after the first
  refusal and twice as long after each one in a row, up to a minute. After 6 refusals in a row for
  one listing the request stops and ends `Failed`, with an error such as
  `the Market Board on Cerberus would not send its listings: ...`.

## Examples

`pi` is your `IDalamudPluginInterface` and `log` your `IPluginLog`. `InvokeFunc` throws
`IpcNotReadyError` (`Dalamud.Plugin.Ipc.Exceptions`) when Market Terror is not loaded.

Version check:

```csharp
try
{
  if (pi.GetIpcSubscriber<int>("MarketTerror.ApiVersion").InvokeFunc() != 1)
  {
    log.Warning("Unsupported Market Terror IPC version.");
  }
}
catch (IpcNotReadyError)
{
  log.Warning("Market Terror is not loaded.");
}
```

Buy every listing of two items in Europe at or under 120 gil, spending at most 1,000,000:

```csharp
var reason = pi.GetIpcSubscriber<string, string>("MarketTerror.CanReach").InvokeFunc("Europe");
if (reason.Length > 0)
{
  log.Warning(reason);
  return;
}

var (requestId, error) = pi.GetIpcSubscriber<uint[], string, int, long, long, (int, string)>("MarketTerror.BuyItems")
  .InvokeFunc(new uint[] { 5057, 5058 }, "Europe", 0, 120, 1_000_000);

if (requestId == 0)
{
  log.Warning($"Market Terror refused: {error}");
}
```

Buy one NQ stack of 99 on Cerberus at or under 120 gil each:

```csharp
var (requestId, error) = pi.GetIpcSubscriber<uint, string, bool, int, long, (int, string)>("MarketTerror.BuyListing")
  .InvokeFunc(5057, "Cerberus", false, 99, 120);
```

Listen for results (subscribe once, unsubscribe in `Dispose`):

```csharp
private ICallGateSubscriber<int, uint, bool, int, string, long, object> listingBought = null!;
private ICallGateSubscriber<int, string, object> requestFinished = null!;

public void Hook(IDalamudPluginInterface pi)
{
  this.listingBought = pi.GetIpcSubscriber<int, uint, bool, int, string, long, object>("MarketTerror.ListingBought");
  this.requestFinished = pi.GetIpcSubscriber<int, string, object>("MarketTerror.RequestFinished");
  this.listingBought.Subscribe(this.OnListingBought);
  this.requestFinished.Subscribe(this.OnRequestFinished);
}

public void Dispose()
{
  this.listingBought.Unsubscribe(this.OnListingBought);
  this.requestFinished.Unsubscribe(this.OnRequestFinished);
}

private void OnListingBought(int requestId, uint itemId, bool hq, int quantity, string world, long totalPaid)
  => this.log.Info($"#{requestId}: bought {quantity}x {itemId} on {world} for {totalPaid} gil");

private void OnRequestFinished(int requestId, string state)
  => this.log.Info($"#{requestId} finished: {state}");
```

Poll a request (once a second is plenty):

```csharp
var json = pi.GetIpcSubscriber<int, string>("MarketTerror.GetResult").InvokeFunc(requestId);
if (json.Length > 0)
{
  using var report = JsonDocument.Parse(json);
  var state = report.RootElement.GetProperty("state").GetString();
  var spent = report.RootElement.GetProperty("spent").GetDouble();
}
```

Cancel one request, or everything, and check it is safe to switch characters:

```csharp
pi.GetIpcSubscriber<int, bool>("MarketTerror.Cancel").InvokeFunc(requestId);
pi.GetIpcSubscriber<int, bool>("MarketTerror.Cancel").InvokeFunc(0);

var busy = pi.GetIpcSubscriber<bool>("MarketTerror.IsRunning").InvokeFunc();
```
