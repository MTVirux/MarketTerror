# MarketTerror
Market board information plugin for XIVLauncher / Dalamud

# THIS IS NOT THE ORIGINAL PLUGIN. THIS VERSION WAS MODDED BY MTVIRUX

## Usage

Open the window with `/pmb`, `/mt` or `/marketterror`, or from the plugin installer.

Add `buylist` (or `shoppinglist`) to any of those commands to toggle the buy list window, e.g. `/mt buylist`.

## Features

- Click on market board listings to travel to that world's market board through `/li <world> mb`; a North America <-> Europe trip, which Lifestream's `/li` does not list, goes as a data centre transfer through Lifestream's IPC instead (Requires [Lifestream](https://github.com/NightmareXIV/Lifestream?tab=readme-ov-file#installation))
    - Quickly teleport to the world where items are listed
    - Toggle the feature on/off in plugin settings

## IPC

Other plugins can make Market Terror buy off the Market Board through IPC. It is off by default: switch on "Buy from the shopping list" and "Let other plugins buy" in the plugin settings.

See [docs/IPC.md](docs/IPC.md) for the endpoints, limits and examples.
