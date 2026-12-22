# Test: auto hub (TEST ONLY)

Gets unattended simulator runs (`tools/run-sim-test.ps1`) from the start screen to the hub. Never
install it for real play.

Three steps, as for a player:
1. About 5 s after `MainMenuController.Update` starts, it finds the save slot buttons
   (`Object.FindObjectsOfType(SaveSlotButtonNew, false)`) and calls `LoadSlot()` on the first saved
   slot. That switches the profile and starts a scale tween. The tween's callback,
   `MainMenuController.<LoadSlot>b__14_0`, hides the menu (so its `Update` stops) and shows the
   `StartupOptions` panel.
2. From `StartupOptions.Update`, 3 s after the panel appears, it calls `StartupOptions.Continue()`,
   which loads `SceneDef_Hub` (`hubScene`). It retries once a second, at most 15 times, until
   `FLSceneManager.IsLoadingNewScene` is true.

3. From `Player.Update`, about 5 s after the hub has loaded, it checks for an active `VendOS`. The hub
   vendo starts only when the player is near, and spawn is too far, so it calls
   `Player.Teleport` to a spot in front of it. It repeats every 5 s, at most 5 times.

0.1.x pressed only the slot and stopped at the options panel. 0.2.0-0.3.0 stayed at spawn, so the vendo
started only if someone walked there (runs 21-23: never). Run 25: `VendOS.Start` 0.15 s after the
teleport, 41 s after the mods' setup.

It also logs the code offsets (in libil2cpp.so) of the methods involved, for disassembly with the
NDK's `llvm-objdump`.
