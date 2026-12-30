# Developing ValheimNewUI

Install the .NET 10 SDK, Valheim and BepInEx. Run these commands from the repository root in PowerShell or a macOS shell.

```sh
dotnet build -c Release
dotnet run --project tests/PlayerCards
dotnet run --project tests/RecipePins
dotnet run --project tests/UpdateNotice
```

The test projects are console programs. PlayerCards and RecipePins run without the game. UpdateNotice uses Newtonsoft.Json from the game. The mod targets netstandard2.1 and references Valheim and BepInEx directly. Building leaves the game untouched. The output is `bin/Release/netstandard2.1/ValheimNewUI.dll`. For in-game testing, copy only this DLL into an isolated installation's `BepInEx/plugins` folder while the game is closed.

## Finding game files

The default Steam locations are `%ProgramFiles(x86)%\Steam\steamapps\common\Valheim` on Windows and `~/Library/Application Support/Steam/steamapps/common/Valheim` on macOS. For another library, set the game root for the current shell before running the commands above.

```powershell
$env:VALHEIM_GAME_DIR = 'D:\SteamLibrary\steamapps\common\Valheim'
```

```sh
export VALHEIM_GAME_DIR="/Volumes/Games/SteamLibrary/steamapps/common/Valheim"
```

For a single build, `dotnet build -c Release "-p:GameDir=..."` takes precedence. The root contains `BepInEx/core` and either `valheim_Data/Managed` or `valheim.app/Contents/Resources/Data/Managed`. For split installations, pass `"-p:CoreDir=..."` and/or `"-p:ManagedDir=..."`. To inspect resolved paths, run `dotnet msbuild -getProperty:GameDir,ManagedDir,CoreDir`.

## Location title shader

The build embeds all `shaders/*.bundle` files. Windows uses `location-negative.standalonewindows64.bundle`, macOS uses `location-negative.standaloneosx.bundle`. Without a matching bundle the title uses its regular material. Check the target bundle before packaging. The Unity Editor is only needed when rebuilding a bundle.

## In-game smoke tests

Read [.agents/skills/valheim-local-multiplayer/SKILL.md](.agents/skills/valheim-local-multiplayer/SKILL.md) before running the test. With Steam running, use `python tools/local-multiplayer/run.py` on Windows or `python3 tools/local-multiplayer/run.py` on macOS. Use the same command with `--solo` to check the HUD and open and close the inventory on the host without opening a listener. The two-client run also checks that each HUD receives a remote player card and reports portrait availability. The first run needs space for two game copies. Further runs reuse them and refresh the mod and harness DLLs. Only DEVBLACKT and DEVBLACKT2 in the isolated local DEVWORLD are allowed. Never copy or change other saves.

### Portal checks

Both options under **Modern UI → Gameplay** default to on. `PortalTransition` replaces the distant teleport screen with a uGUI tunnel. `FastPortals` changes the timing of linked portals in single player. Short dungeon transitions keep their normal fade.

The tunnel uses point-filtered textures and the game's uGUI material. The `portal-runes` atlas contains 16 runes, a square ember and a trail in one row. Both `portal_wood` and `portal_stone` use the same animated ring of light in the tunnel. Check that the physical frame disappears with the entrance view and that the destination opens inside the glow, including trips between the two portal types.

Test a restricted item in both directions. If the game refuses a trip, the ordinary HUD and item restriction message should remain visible. For a permitted trip, check the pull at different camera distances. The scene and HUD should spiral into the portal's active glow from all sides. The opening should move smoothly to the screen centre as the runes fly outward. Verify HUD restoration at the destination.

For manual verification in the isolated world, compare the same linked portals with both options off and on. Measure from an accepted teleport until `Player.IsTeleporting()` clears. Check whether the destination zone was already loaded before each run. Keep screenshots out of timed runs. Confirm the game still checks `ZNetScene.IsAreaReady` and `ZoneSystem.FindFloor` before an early arrival. In multiplayer, expect the original timing and a tunnel only on the travelling player's screen.

After returning the test character to the starting position, let background location loading finish before closing the game. In Valheim 1.0.32 we reproduced a `LocationProxy.OnDestroy` exception during immediate shutdown even with all portal patches removed. Check the log for `Game - OnApplicationQuit` to distinguish shutdown errors from errors during travel.

### Remote map markers

With position sharing enabled, check the same remote pin on the round HUD and the large map. Walk in and out of streaming range. Nearby markers follow scene transforms. Beyond that range, two updated clients exchange up to eight position samples per second while moving and one per second at rest. A vanilla sender falls back to the game's public list outside streaming range. Toggle sharing off and verify the marker and any active beam disappear when the public list updates.

Check a short trip and a trip between portals over 4 km apart. Measure from receipt of the destination to the pin reaching it. The animation lasts 0.65 to 3.9 seconds. Pan and zoom during the flight and switch map modes to check alignment and clipping. The beam should fade at arrival. Without a teleport event, a horizontal jump over 80 m is treated as a teleport, so a long gap in updates can also trigger the effect.
