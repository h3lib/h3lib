# Test: auto hub (TEST ONLY)

Meant to let unattended simulator runs (`tools/run-sim-test.ps1`) get past the start screen to the hub.
It doesn't manage that yet. About 5 s into the menu it finds the save slot buttons
(`Object.FindObjectsOfType(SaveSlotButtonNew, false)`) and calls `LoadSlot()` on the first saved
slot. That returns without an exception, but the hub never loads. A real click switches the save
profile twice and then loads `SceneDef_Hub`. Calling `MainMenuController.LoadSlot(0)` directly gives
only the first profile switch. Probably the rest waits on a fade or on input state. Next idea:
`Footlong.FLSceneManager.SceneTransitionAsync(sceneDef, ...)`.

Never install it for real play.
