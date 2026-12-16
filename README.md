# MarketTerror
Market board information plugin for XIVLauncher / Dalamud

# THIS IS NOT THE ORIGINAL PLUGIN. THIS VERSION WAS MODDED BY MTVIRUX

## Usage

Open the window with `/pmb`, `/mt` or `/marketterror`, or from the plugin installer.

Add `buylist` (or `shoppinglist`) to any of those commands to toggle the buy list window, e.g. `/mt buylist`.

## Features

- Click on market board listings to travel to that world's market board through `/li <world> mb`; a world Lifestream cannot travel to is explained in chat instead (Requires [Lifestream](https://github.com/NightmareXIV/Lifestream?tab=readme-ov-file#installation), 2.6.1.10 or later for North America <-> Europe trips)
    - Quickly teleport to the world where items are listed
    - Toggle the feature on/off in plugin settings
    - When the game turns a World Visit away because the world is congested, Lifestream's travel there is stopped instead of retried; a buy run skips that world for the rest of the run and marks its listings "World congested"

## IPC

Other plugins can make Market Terror buy off the Market Board through IPC. It is off by default: switch on "Buy from the shopping list" and "Let other plugins buy" in the plugin settings.

See [docs/IPC.md](docs/IPC.md) for the endpoints, limits and examples.
