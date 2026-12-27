# Shared runtime (experiment)

Can one mod start .NET inside the game and run other mods as plain DLLs that share one library? Today every mod is NativeAOT and has its
own runtime and its own copy of H3Lib.

`native/host.c` is the mod the loader opens. It starts Microsoft's Mono for Android (`libcoreclr.so` of the .NET 10 runtime pack) and runs
`Host.dll`, which loads every DLL in `mods`. `ModA` and `ModB` both use `Shared.dll`.

`build.ps1` builds it, `run.ps1 -Run 187` tries it in the game and puts everything back. Results are at the end of this file.

## Results (2026-12-27, runs 200 to 207, game 20261210B in Venture, on the simulator, H3MP2's loader 0.3.0)

It works. In run 207 the real H3Lib 0.12 was one `H3Lib.dll`, used by TUNR (its source unchanged) and `ModC`, a small mod with hooks:

- Both loaded, TUNR's app was added to the hub's vendo, and hooks, events, scene changes and `EveryFrame` ran each frame.
- Two DLLs share one library's memory (`ModA`, `ModB`). Exceptions, null references, code made while running, tasks and calls from
  native threads work.
- The game reached the hub and ran at 70 to 72 frames a second for the rest of the run, while a thread made and collected 10 MB each second.
- .NET starts in 0.7 s, H3Lib with two mods in 0.4 s more. 100 player positions through H3Lib take 0.22 ms; NativeAOT wasn't measured.

**What it needed:** the game's garbage collector stops threads with signals 30 (SIGPWR) and 24 (SIGXCPU), and Mono takes the same two. The
game's threads then ended up in Mono's handler: the game quit (run 200) or hung before its first frame (201 to 204). Now Mono runs with
`MONO_THREADS_SUSPEND=coop`, which needs no signals, and `host.c` keeps it from taking those two.

In H3Lib one line differs (`H3LIB_SHARED` in `Native.cs`), as Mono doesn't let us redirect `__Internal`.

**Both loaders, next to other mods (runs 208 to 212, simulator, 2026-12-27).** All reached the hub with 0 failed, TUNR's app was added, and Mono
sent no signal, made no `exit` call and failed no assertion. "All" is H3MP2 1.0.1 with `mode=off`, Cursed 1.5.0, Hub Board, MODR, Raid Profiler,
TESTR (these four with a NativeAOT runtime each) and the C++ Sandbox Vendo.

| Run | Game | Loader | Other mods | .NET started after | H3Lib, ModC, TUNR |
|---|---|---|---|---|---|
| 208 | 20261221A | Holster 0.1.0 | none | 0.7 s | 0.4 s |
| 209 | 20261221A | Holster 0.1.0 | all | 1.7 s | 1.2 s |
| 210 | 20261210B | H3MP2 0.3.0 | all | not noted | 0.3 s |
| 211 | 20261221A | Holster 0.1.0 | all | 1.4 s | 1.1 s |
| 212 | 20261210B | H3MP2 0.3.0 | all | 0.8 s | 0.4 s |

About 70 to 72 frames a second once in the hub. It starts slower with Holster's loader and all mods; why wasn't looked into. That loader calls
`load()` on Unity's thread, so the game waits for it. The runs are made with `version.sh`.

**Not tried:** a real headset, H3MP2 online, apptest's whole suite, long sessions, pressing anything in TUNR.

**Still made for one mod per library:** the log tag, `ModHost`, icons and models built into a mod (`VendoIcon`, `ModelFiles`), the mod's id in
`WristMenu`. `Config` and `SaveData` weren't checked. A mod can't be told apart in the log yet.

**Size:** 47 MB, of which H3Lib is 20 MB and .NET 26 MB, with nothing left out yet.
