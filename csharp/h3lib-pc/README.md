# H3Lib in RETUBED

A BepInEx plugin that runs H3Lib and the mods made with it in [RETUBED](https://github.com/TimBuckrue/RETUBED), H3VR2 rebuilt for Windows. The mods
are the same `.qmod` files as on Quest. It needs your own RETUBED with its mods switched on; no file of the game or of BepInEx is in here.

```powershell
.\csharp\h3lib-pc\build.ps1 -Dotnet <dotnet.exe> -Game <RETUBED>\app\recompdata -Runtime <dotnet>\shared\Microsoft.NETCore.App\10.0.16
```

Copy the folder `bin\H3Lib` it makes to `recompdata\mods\BepInEx\plugins`, and put the mods' `.qmod` files in that folder too.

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

**Not tried:** a real headset. **Size:** 96 MB, nearly all of it .NET.
