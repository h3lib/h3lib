# Test: auto hub (TEST ONLY)

Gets unattended simulator runs (`tools/run-sim-test.ps1`) from the start screen to the hub. Never
install it for real play.

Starting is two presses, as for a player:
1. About 5 s after `MainMenuController.Update` starts, it finds the save slot buttons
   (`Object.FindObjectsOfType(SaveSlotButtonNew, false)`) and calls `LoadSlot()` on the first saved
   slot. That switches the profile and starts a scale tween. The tween's callback,
   `MainMenuController.<LoadSlot>b__14_0`, hides the menu (so its `Update` stops) and shows the
   `StartupOptions` panel.
2. From `StartupOptions.Update`, 3 s after the panel appears, it calls `StartupOptions.Continue()`,
   which loads `SceneDef_Hub` (`hubScene`). It retries once a second, at most 15 times, until
   `FLSceneManager.IsLoadingNewScene` is true.

0.1.x pressed only the slot and stopped at the options panel. Run 19: hub load started 3 s after the
slot press; the hub vendo's `VendOS.Start` ran about 47 s later with no one moving.

It also logs the code offsets (in libil2cpp.so) of the methods involved, for disassembly with the
NDK's `llvm-objdump`.
