# AutoCrafter Limits Reworked

Set when each Auto-Crafter stops, so it doesn't fill your storage or use up your last ingredients.

This is a rework of [AutoCrafter Limits](https://github.com/rodikh/AutoCrafterLimits-PlanetCrafter-Mod) by rodikh. It works with the Magnetaris update and has a new window and a range setting.

![The limits window, next to the Auto-Crafter screen](screenshot.png)

It also fixes the constant stutters the original caused in big bases:

| Stutters per minute | Original | Reworked |
|---|---|---|
| Caused by Auto-Crafters | about 180 | about 5 |
| Total | about 190 | about 20 |

Measured on the same save, with about 35 Auto-Crafters and a 500 m range.

## Features

- Stop crafting once you have enough of an item.
- Keep a minimum of each ingredient in reserve.
- Count items in range of the machine or on the whole planet.
- Change the range of every Auto-Crafter, or of a single one. You no longer need a separate mod like AutoCrafter Mod for that.
- See why a machine is paused and which ingredients are short.

## How to use

Open an Auto-Crafter, choose a recipe and click **Limits** next to its image. Each machine has its own limits. Choosing another recipe resets them.

## Config

In `BepInEx\config\rodikh.planetcrafter.autocrafterlimits.cfg`, you can change the default range (20 m, like the game) and the amounts filled in when you first switch on a limit (30).

## Installation

1. Install [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) (x64) and start the game once.
2. In `BepInEx\config\BepInEx.cfg`, set `HideManagerGameObject = true`.
3. If you have the original AutoCrafter Limits or AutoCrafter Mod, remove them. This mod replaces both and would conflict with them. Your limits are kept.
4. Install this mod with Vortex, or put `AutoCrafterLimits.dll` in `BepInEx\plugins`.

Tested in single player on game version 2.206.

## Credits

Original mod by rodikh. Rework by Nospye, made with AI assistance. MIT license.
