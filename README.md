# (UI) Hud Remover

Hides HUD elements with seperate settings. does not add or change gameplay.
Made with OLED monitors in mind, thats why i made this mod.

## Installation

1. Install [BepInEx](https://github.com/BepInEx/BepInEx/releases) for Planet Crafter.
2. Copy `HudRemover.dll` into the game's `BepInEx/plugins/` folder.
3. To edit the mod's settings in game, install the [UI Mod Config Menu](https://github.com/akarnokd/ThePlanetCrafterMods#ui-mod-config-menu).

## Configuration

- `Show Other HUD` controls elements that do not match a known category.
- `Show Crosshair` turns the crosshair on or off.
- `Crosshair Idle Timeout` hides the crosshair after the chosen number of seconds without keyboard, mouse, or gamepad input. Use `0` to turn this off.
- Oxygen, Water, and Health/food can be shown only when low. `Low Threshold` sets the level; `0.25` means 25%.
- `Show In Inventory` shows the game's default HUD only while the inventory is open.

## Build from source

To build from source, obtain `UnityEngine.UI.dll` and `Unity.InputSystem.dll` from your local `The Planet Crafter/Planet Crafter_Data/Managed/` installation and place them at:

- `bin/Debug/netstandard2.1/UnityEngine.UI.dll`
- `bin/Debug/netstandard2.1/Unity.InputSystem.dll`

These game files are not included in this repository. NuGet restores the other build dependencies.

Run `./build.sh` in this folder, then copy `output/HudRemover.dll` to the game's `BepInEx/plugins/` folder.
