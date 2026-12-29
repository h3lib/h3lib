# The mod H3Lib

H3Lib as one mod that others share. `h3lib.qmod` holds .NET, `H3Lib.dll` and [Hub Board](#hub-board); a mod made with it is a DLL of a few
kilobytes inside a small `.so`. `tools/new-mod.ps1` makes mods of this kind. The other way, with the library and a NativeAOT runtime compiled into
each mod, still works and is what `build.ps1` of the older mods in this repo does.

```powershell
.\csharp\h3lib-mod\build.ps1                                   # build\h3lib.qmod
.\csharp\H3Lib\build-mod.ps1 -ModDir .\csharp\testr -Shared    # testr\build\shared\testr.qmod, which needs h3lib.qmod
```

The runtime is the NuGet package `microsoft.netcore.app.runtime.linux-bionic-arm64`, which the build downloads the first time. Its version is in
`H3Lib.csproj`; the mod is tested with that one.

## What a mod gets from it

- One library for all: what one mod switches on, such as infinite ammo, others can see.
- The same source as before. Log lines, icons, models and the part of the wrist menu are still each mod's own: H3Lib looks at whose code is on
  the stack (`ModIdentity` in `Mod.cs`), also for exceptions that it catches.
- A fix in H3Lib reaches every mod without building them again. So what mods use may not be renamed, removed or given other arguments, not
  even optional ones: a mod that was built before would no longer find it.
- `mod.json` gets a dependency on `h3lib`. Without H3Lib a mod does nothing and says so in the log. One built with a newer H3Lib isn't started.
- All mods together can hook 160 different methods with `Hook.Before` and `Hook.After` (`HookStubs`), not 160 each.

## How it works

1. `setup()` of every mod's `.so` (`native/stub.c`) puts the address of its DLL in a list, which starts at an environment variable. All
   `setup()`s come before the first `load()`, so the order of the mods doesn't matter.
2. `load()` of `libh3lib.so` (`native/host.c`) writes .NET's files to the game's `files/h3lib`, only if they changed, starts Mono, and calls
   `SharedHost.Start`. That loads each DLL from memory and runs `OnSetup` and `OnLoad`.
3. `late_load()` runs every `OnLateLoad`.

**Signals:** the game's garbage collector stops threads with signals 30 (SIGPWR) and 24 (SIGXCPU), and Mono takes the same two. The game's
threads then ended up in Mono's handler: the game quit (run 200) or hung before its first frame (201 to 204). Now Mono runs with
`MONO_THREADS_SUSPEND=coop`, which needs no signals, and `host.c` keeps it from taking those two.

**Another .NET in the game** (Condiment has one): a loaded library is found by its name, so ours would get the other one's `libSystem.Native.so`.
`build.ps1` names ours `libH3Libs.Native.so`, and `our_library` in `host.c` gives it to Mono.
Ours starts last, so it sees the other one's exceptions (SIGSEGV) first and must pass them on at once: `mono_set_signal_chaining`, never
`mono_set_crash_chaining`, which writes a crash report first and ended the game with RETUBED Co-op (run 510; fixed in 511).

## Hub Board

Pages on the board right of the hub's stairs. It starts at the game's own; touch `<` and `>`, or point at them and pull the trigger.

| Page | |
|---|---|
| Your own | from `board.txt` in the game's `files` folder, if you make one: `# Title`, then its text |
| Mods | what is installed, with versions, what is off, and what didn't start and why |
| Of mods | `ModPages.Add("TUNR", "Hold a gun and ...")`, see `H3Lib/src/ModPages.cs` |
| Numbers, Errors | for who makes mods, only with `hub_board_debug=on` |

Settings, in `h3lib.cfg`, which H3Lib makes the first time it runs: `hub_board=off` leaves the board alone, and so does the old mod Hub Board, if it is still
installed. `hub_board_debug=on` adds the last two pages.

It can't take anything else down: if the board isn't there or something in it fails, it writes one line in the log and takes itself away. A mod's
page that fails says so on that page. It works only while a player is within 5 m. The code is `src/HubBoard.cs` and `src/BoardPages.cs`.

## Tested (2026-12-27, on the simulator)

| Run | Game, loader | Mods | |
|---|---|---|---|
| 213 | 20261221A, Holster | ShareCheck, TUNR, TESTR | 0 failed; 72 frames a second in the hub |
| 214 | 20261221A, Holster | apptest, whole suite | 1 of 365 failed: the check came after its sound had ended; it no longer depends on that |
| 215 | 20261210B, H3MP2's | apptest, TUNR, TESTR; next to H3MP2 1.0.1 (off), Cursed, and MODR and Hub Board of the old kind | 0 of 365 failed |
| 216 | 20261221A, Holster | TUNR without H3Lib | the message in the log |
| 217 | 20261221A, Holster | apptest of the old kind, with H3Lib 0.13 | 0 of 365 failed |
| 256 | 20261221A, Holster | H3Lib 0.14: Hub Board, with a mod that can't start | 0 failed |
| 258 | 20261221A, Holster | the same, with `hub_board_debug=on` and a `board.txt` | 0 failed |
| 261 | 20261221A, Holster | the same, with `hub_board=off` | the board left alone: the test finds no buttons |
| 269 | 20261221A, Holster | apptest, whole suite, H3Lib 0.14 | 0 failed |
| 271 | 20261221A, Holster | apptest of the old kind, H3Lib 0.14, whole suite | 0 of 365 failed |
| 274 | 20261210B, H3MP2's | Hub Board; next to TUNR, TESTR, MODR, Cursed, Raid Profiler, Sandbox Vendo | 0 failed |
| 275 | 20261221A, Holster | the same, with Caleb's guns and H3MP2 1.0.1 (off) too | 0 failed |
| 276 | 20261210B, H3MP2's | apptest, whole suite, next to the mods of 274 | 0 failed |
| 285 | 20261221A, Holster | apptest of the old kind, H3Lib 0.15, only `maps` | 0 failed; the picture looks right |
| 289, 291 | 20261210B, H3MP2's | H3Lib 0.15 with Toppings: a pistol of our own with maps in `.ktx` | they show, and it shoots; a check of the test itself failed |
| 292 | 20261221A, Holster | apptest of the old kind, H3Lib 0.15, whole suite | 0 of 379 failed |
| 293 | 20261221A, Holster | the mod of the first-mod guide, all built from a fresh clone | its app works |
| 296 | 20261210B, H3MP2's | H3Lib 0.15 with Toppings: melee | 0 of 100 failed |
| 297 | 20261210B, H3MP2's | apptest of the old kind, H3Lib 0.15, whole suite | 0 of 379 failed |
| 300 | 20261221A, Holster | the `h3lib.qmod` of release 0.15.0; apptest, whole suite | 0 of 379 failed |
| 305 | 20261221A, Holster | the same file; Hub Board, next to the mods of 275 | 0 failed |
| 311 | 20261221A, Holster | the same file; TUNR built with 0.13 | its app opens |
| 313 | 20261210B, H3MP2's | the same file; apptest, whole suite, next to the mods of 274 | 0 failed |
| 314 | 20261221A, Holster | H3Lib 0.15.1; Hub Board, without an `h3lib.cfg` | it makes the file; 0 failed |
| 315 | 20261221A, Holster | the same, with an `h3lib.cfg` that says `hub_board_debug=on` | the file is left as it was; 0 failed |
| 316 | 20261210B, H3MP2's | the same; apptest, whole suite, next to the mods of 274 | 0 failed |
| 326, 333 | 20261210B, H3MP2's | apptest of the old kind, H3Lib 0.16: only `sound`, then the whole suite | 0 failed |
| 334 | 20261221A, Holster | the same, whole suite | 0 failed |
| 338 | 20261221A, Holster | the `h3lib.qmod` of release 0.16.0; apptest, whole suite | 0 of 387 failed |
| 340 | 20261210B, H3MP2's | the same files, next to the mods of 274 | 0 of 388 failed |
| 342 | RETUBED | the `.zip` of release 0.16.0, the same apptest, and TUNR | 0 of 372 failed |
| by hand | 20261221A, Holster | the file of release 0.15.0; 30 minutes of play with the mods of 275 | no errors of H3Lib or the mods in the log |

`tools/test-version.ps1` makes such a run. Before that an experiment tried the idea in runs 200 to 212; it is in git at `317b242`.

.NET takes about 0.7 s to start, and mods 1 to 4 s more: code is compiled when it first runs, so a first time can also take longer than with
NativeAOT.

**Not tried:** a real headset, H3MP2 online, long sessions, two mods with buttons on the wrist menu, a mod that
needs a newer H3Lib, C# MODR, TIMR, TWEAKR and Sandbox Vendo of this kind (they build).

**Size:** 15 MB to download, 47 MB installed, of which H3Lib is 20 MB. Nothing is left out yet. The file is there four times: twice in the
mod folders, once as the loader's copy, and unpacked.
