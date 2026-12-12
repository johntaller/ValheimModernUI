---
name: valheim-local-multiplayer
description: Run and verify two isolated Valheim clients for ModernUI multiplayer tests on Windows or macOS. Use for local co-op, two-player and loopback testing.
---

# Local multiplayer

**Never touch other character or world saves.** Only use host DEVBLACKT, client DEVBLACKT2 and world DEVWORLD. Never open the normal game's save manager, browse or copy personal saves, modify Steam Cloud settings, move cloud saves, or install the harness in the original game. Create missing test data locally in the isolated copies. Leave any same-named cloud originals alone.

1. Work from the repository root. Check for Steam running with Valheim available, Python 3.10+, .NET 10 SDK and BepInEx in the game's directory. For a non-default Steam library set VALHEIM_GAME_DIR to the game root. Check for an ongoing test before launching. Only one agent runs the pair. Other agents may observe the same run.
2. Run `python tools/local-multiplayer/run.py` on Windows or `python3 tools/local-multiplayer/run.py` on macOS. Allow time for both games to load and for first-time world generation. Keep the command alive through shutdown.
3. The runner checks .scratch for copies before provisioning. Reuse .scratch/multiplayer/host and .scratch/multiplayer/client. If present, refresh only the two plugin DLLs in each. Never duplicate, delete or reset existing copies. Stop on unknown, incomplete or linked copies, unrelated saves or a busy port. Report the reason instead of working around the isolation checks.
4. The harness selects the two exact local profiles and creates the local world if absent. Each copy uses a separate qa-saves directory and disables cloud storage for that process. No manual character selection is needed. If a menu stalls, inspect the test logs, never choose another character or world.
5. Require fresh `QA verified DEVBLACKT in DEVWORLD with both players` and `QA verified DEVBLACKT2 in DEVWORLD with both players` in the respective BepInEx/LogOutput.log files, plus a successful command exit. A listening port, a join attempt or two windows alone are insufficient. Check player.log in each copy for errors. Report results and whether copies were reused.
6. By default the runner exits the client then the host gracefully. If interrupted, request shutdown by creating an empty file named `quit` inside the specific managed copy's qa-saves directory, client first. Never kill all Valheim processes or remove saves.
