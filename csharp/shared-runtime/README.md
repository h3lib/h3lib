# Shared runtime (experiment)

Can one mod start .NET inside the game and run other mods as plain DLLs that share one library? Today every mod is NativeAOT and has its
own runtime and its own copy of H3Lib.

`native/host.c` is the mod the loader opens. It starts Microsoft's Mono for Android (`libcoreclr.so` of the .NET 10 runtime pack) and runs
`Host.dll`, which loads every DLL in `mods`. `ModA` and `ModB` both use `Shared.dll`.

`build.ps1` builds it, `run.ps1 -Run 187` tries it in the game and puts everything back. Results are at the end of this file.
