# MODR (C#)

A vendo app that lists your installed mods with their version and author, and turns them on and off.
Written in C# on [H3Lib](../H3Lib)'s `VendoApp`. Don't install it together with the
[C++ MODR](../../mods/modr), which only lists mods: whichever loads second finds a MODR app already
there and does nothing.

Build: `.\build.ps1 -Ndk D:\Android\android-ndk-r30` → `build\modrcs.qmod`.

Switching a mod off moves its files from `<ModData>/Modloader/early_mods` (or `mods`) to
`Modloader/off/early_mods` (or `mods`); on moves them back. The loader reads the folders when the game
starts, so changes need a restart, and MODR says so. MODR can't switch itself off. Without MODR, move the
file back by hand.

| File | What |
|---|---|
| `src/Modr.cs` | The app |
| `src/ModList.cs` | Reads the manifests and moves the files |

Limits: MODR doesn't know which mods need each other, and the list is read when the vendo starts.

Status: **0.4.0**, 2026-12-22, XR simulator: Sandbox Vendo switched off (run 47), not loaded after a
restart and switched on again (run 48), by simulated clicks. Not tried by hand in the hub, or on a Quest.
**0.4.1** also works on a vendo that was copied with MODR already on it (H3Lib 0.7.1; run 55, with TWEAKR).
0.3.x was a copy of the C++ mod's list.
**0.5.0** has its own look: a dark purple page, a panel per mod, green and grey switches and larger text; a mod
waiting for a restart gets an amber panel.
