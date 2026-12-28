# H3Lib in RETUBED

**To play:** get `H3Lib-H3Lib-<version>.zip` from the [releases](https://github.com/h3lib/h3lib/releases) and install it on RETUBED's Mods page. The rest is about how it is made.

A BepInEx plugin that runs H3Lib and the mods made with it in [RETUBED](https://github.com/TimBuckrue/RETUBED), H3VR2 rebuilt for Windows. The mods
are the same `.qmod` files as on Quest. It needs your own RETUBED with its mods switched on; no file of the game or of BepInEx is in here.

```powershell
.\csharp\h3lib-pc\build.ps1 -Dotnet <dotnet.exe> -Game <RETUBED>\app\recompdata -Runtime <dotnet>\shared\Microsoft.NETCore.App\10.0.16
```

That makes `bin\H3Lib-H3Lib-<version>.zip`. Install it on the Mods page, and put the mods' `.qmod` files in `recompdata\mods\BepInEx\plugins`.

## What differs from Quest, for who makes mods

- Only mods built with `-Shared`, as `tools/new-mod.ps1` makes them, work here.
- Use `Hook.Before` and `Hook.After`. `Hook.Install`, the fast kind, is only for Quest.
- Use `ModData.Combine` or `ModData.Folder` for files, not `ModData.Path`.
- If the game's method throws an exception, whoever called it gets it, also when it is hooked. On Quest H3Lib logs it.
- Pictures in `.ktx` don't show on a PC. Use PNG.

## Tested (2026-12-28, on the headset simulator)

| Run | Game | Mods | |
|---|---|---|---|
| 321 | RETUBED | TUNR, built for Quest | its app opens, and changes a gun's fire rate and puts it back |
| 324 | Quest 20261221A | apptest, whole suite | 0 of 379 failed |
| 325 | Quest 20261210B | the same file | 0 of 380 failed |
| 328 | RETUBED | the same file | 0 of 364 failed; what is only for Quest is left out |
| 342 | RETUBED | the zip of release 0.16.0, installed with the code of RETUBED's Mods page; apptest and TUNR | 0 of 372 failed |

**Not tried:** a real headset. **Size:** 35 MB to download, 88 MB installed, most of it .NET. Its `coreclr.dll` has
[Microsoft's own terms](https://github.com/dotnet/core/blob/main/license-information-windows.md), which are in the zip.
