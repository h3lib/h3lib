# MODR (C#)

[MODR](../../mods/modr) written in C# on [H3Lib](../H3Lib): a vendo app that lists your installed
mods with their version, author, and whether each is on. Same steps and log lines (tag `MODR`) as the
C++ mod 0.2.1. Don't install both: whichever loads second finds a MODR app already there and does nothing.

Build: `.\build.ps1 -Ndk D:\Android\android-ndk-r30` → `build\modrcs.qmod`.

| File | What |
|---|---|
| `src/Modr.cs` | The `VendOS.Start` hook and the steps, on H3Lib's `VendoApps` |
| `src/Logo.cs` | Draws the logo's pixels |
| `src/ModList.cs` | Reads the manifests and writes the page |

Differences from the C++ one: manifests go through a real JSON parser, and a mod counts as on if any
of its `modFiles` or `lateModFiles` is loaded (C++ looks at the first `modFiles` entry only).

`<ModData>/modr.cfg` works as in C++: `step=N` (1 copy FivR, 2 name+colour, 3 logo, 4 text) stops after
step N, `assign=0` keeps FivR's icon.

Status: **0.3.2** ignores slaps on the screen and is on the home screen (H3Lib 0.6; run 42). 0.3.1 ignored
slaps but was missing from the home screen. **0.3.0**, 2026-12-22, XR simulator, on both the hub vendo and Sandbox Vendo's copy. The log,
and the app's name, colour, position, text layout and page text read back from the game, are the same
as C++ MODR's (runs 29 and 31) apart from mod names and versions. Not looked at in the hub yet, and
the `modr.cfg` switches haven't been tried in this version.
