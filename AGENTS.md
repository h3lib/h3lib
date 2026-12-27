# Instructions for AI agents

H3Lib: a C# library for H3VR2 mods, compiled with NativeAOT to an arm64 `.so` that runs inside the game (Unity 6, il2cpp).
Read this whole file first. On the owner's PC also read `HANDOFF.md` (not on GitHub): current state and past mistakes.

## Rules that are never broken

1. **Never push, publish or install into the owner's game without their yes.** `HANDOFF.md` says how to push; never push that file.
2. **Never run the game while the owner plays.** Don't close their Venture; ask. Stop only processes you started.
3. **After every test run the save, mods and settings must be as before.** `tools/test-run.ps1` does it and prints it. Read those lines.
   **Every test that starts the game goes through the test queue** (below), from every session and project. Never start the game around it.
4. Never touch passwords or one-time codes. Leave untracked files you didn't make alone, and don't commit them: use `git add <file>`, not `git add .`.
5. **Never claim what you didn't see.** "It builds" is not "it works". Say which was checked: built, run in the simulator, or tried by hand.
6. Don't edit `csharp/H3Lib/generated/`; it comes from `tools/gen_wrappers.py`.

## How to work, step by step

1. `git status`, `git log --oneline -5`, and the end of `HANDOFF.md`: where the work stopped and the next run number. Make a branch.
   Hundreds of changed files you didn't touch? That is line endings: use `git -c core.autocrlf=true status`, and the same for `diff` and `add`.
2. Find something similar that already works and copy its shape. Look in `docs/guide/recipes.md`, `csharp/H3Lib/README.md`, then `csharp/apptest/src`.
3. Look up every game class and member before using it (next section). **Never guess a name or a signature.**
4. Make the smallest change that does the job. One thing at a time.
5. Build, **after** the edit has finished: an edit and a build sent together can build the old code. Fix the first error first; later ones
   are often caused by it.
6. Add a check to `csharp/apptest` that would fail without your change, and run it in the game.
7. Wait for the run to end and read the log, not only the last line. Look at the pictures if it is something to see.
8. Update the docs that mention it, commit with a message that says what changed and what was tested.

Stuck after two tries of the same idea? Stop. Write down what you know, what you assumed, and test the assumption with a `Log.Info`.

## Finding things in the game's code

```bash
grep -n "partial class Magazine\b" csharp/H3Lib/generated/*.g.cs     # the wrapper; its members are below it
grep -rn "LoadWithDefaultRound" csharp/*/src docs/guide               # who uses it already, and what is known
```

- The wrappers have the exact types. `Outer.Inner` in the game is `Outer_Inner` here; namespaces start with `H3Game.`.
- Generated files are huge (11 MB). Search them, never read them whole.
- `docs/guide/notes/*.json` say what members do, with `sure`: `tested`, `clear` or `guess`. **Don't build on a `guess`; test it first.**
- The game's method bodies are not available. A name is only a hint. Several plausible names turned out to do nothing.

## Commands (PowerShell, from the top folder)

```powershell
.\tools\new-mod.ps1 "My Mod"
.\csharp\apptest\build.ps1 -Ndk D:\Android\android-ndk-r30      # the same for every mod folder; up to a minute
.\tools\test-run.ps1 -Run 156 -Without testr,modrcs,hubboard,raidprof -Cfg 'damage=on' -Limit 280   # the whole suite; about 3 minutes
.\tools\test-run.ps1 -Run 157 -Extra D:\H3VR2\csharp\testr -Press 'TESTR|Press me'
python tools\gen_guide.py metadata\h3dump.json                  # after changing notes
python tools\gen_functions.py                                   # after changing public functions or their comments in csharp\H3Lib\src
```

- `test-run.ps1` uses game 20261210B. `test-version.ps1` runs mods you name on another version (20261221A) and puts its data folder back. If it was cut
  off, `.\tools\test-version.ps1 -Restore`. H3Lib's wrappers are from 20261221A; a change to them must pass on both.
- Changing `csharp/H3Lib` changes nothing until each mod is **built again**: the library is compiled into it.
- Except mods built with `-Shared`, which use the one in `h3lib.qmod` (`csharp/h3lib-mod/README.md`). Don't change what those already use.
- So each mod also has its **own copy** of the library's memory. `GameGuns.HasInfiniteAmmo` in apptest doesn't know what another mod
  switched on: check what the game itself shows, such as the rounds in the gun.
- Wait for the output of **your** run, by its own file. The newest output file can still be the last run's, and says all is well.
- Leave out the owner's own C# mods with `-Without`, as above, for a test of one thing at a time. A vendo takes one app of a name: two mods with
  an app of the same name, and the second never appears.
- The game runs from a copy of Venture's runtime, `test-backup\venture`, on the second virtual desktop, with its sound on S/PDIF, so the owner can use the
  PC. The headset may give a moment of sound at the start. How: `tools/quiet-window.ps1`, and `-Quiet` in `run-sim-test.ps1`.
- Run tests in the background and wait for the end. Every run has a new number; the logs are your evidence.
- One group only, in about a minute: `-Cfg 'only=hands'`; the names are in `RunSlow` in `AppTestMod.cs`. The whole suite still has to pass at the end.
- Good: `app test done, 0 failed`, and `True` for every "matches backup", "same" and "save is as before".
- `app test done` never appeared: look for `load failed`, `signal 6` or `Fatal` in the log, and at the last line your mod wrote.
  Nothing there? Compare with the last run that worked: which mods were installed (`setup done` lines) and which line is missing. Then
  leave out **all** the other mods at once; if it works, put them back one by one. One run answers more than reading code for ten minutes.
- `settings changed since the backup; not testing`: the owner changed a setting or has a new mod. Look which `.cfg` it is. If a mod of theirs
  wrote it, copy that one file to `test-backup\cfg-before-tweakr` and tell them. Never change or delete theirs to get past this.
- Errors with "on purpose" in them are part of the tests.

## The test queue: one run at a time

Several sessions work here at once, and two runs at the same time spoil each other's save and mods. So they stand in line:

```powershell
D:\H3VR2\tools\test-queue.ps1                    # who is testing and who is next
.\tools\test-run.ps1 -Who 'Guide' -About 'does the bolt lock' -Cfg 'only=parts'     # stands in line by itself; so does test-version.ps1
D:\H3VR2\tools\test-queue.ps1 -Who 'Toppings' -About 'keeping an item' { param($Run) .\testitems\try.ps1 -Run $Run }     # any other script
```

- Say with `-Who` which session you are and with `-About` why you test, in words the owner understands: the small window on the second desktop
  (only one, the newest run's) shows them, with the step, what it tests and who is next. New steps in apptest announce themselves: give them an `About` in `RunSlow`.
- Leave out `-Run`: you get the next free number, and `run 188: our turn` says which. Several starts in one script: `-Runs 3`.
- Start it in the background, as the wait can be long (60 minutes at most, `-Wait`). While you are in line you can edit, but **don't build a mod
  that your run will use** and don't close your session. To leave the line, stop your own process.
- Every run also opens a window on the first desktop, with a camera to fly around the game (`csharp/freecam`); the owner wants that. It costs frame time while it is
  open: use `-NoFreecam` for runs that measure the frame rate, and only for those. A run script of your own calls `Start-Freecam` and
  `Stop-Freecam` from `tools/freecam.ps1`.
- It always is the copy in `D:\H3VR2\tools`, also from a worktree or another project. `run-sim-test.ps1` refuses to run outside a turn.
- `a run was cut off`: nobody goes on until the game is as it was. If it was yours, clean up (next section), then `test-queue.ps1 -Clear`. If not,
  ask that session or the owner; don't clear another's run, and don't delete files in `test-backup\queue`.

## A test run isn't over until the game is put back

`test-run.ps1` puts the save, mods and settings back at its **end**. If your session or the script is stopped before that, the owner is left
with the test mods, without their own, and with a save the test changed. This has happened.

- Don't end your turn or say you are done while a run is going, unless your tool really wakes you when it ends. Say "a test is running,
  please don't close me or start the game", and when it will be over.
- Before your first run, and after any that was cut off, check for leftovers: `apptest` or `testautohub` in the game's `Mods` folder.
- To clean up, with the game closed: `.\tools\restore-mods.ps1`, then compare `Modloader`, `Mods` and the `.cfg` files with the backup, as the
  end of `test-run.ps1` does. The save from just before the run is the newest folder in `test-backup\saves`. **Ask before putting it back**, and
  say which files differ and when they were written: if the owner has played since, it would wipe that.
- Commit what works before a long run, and write the next step in `HANDOFF.md`, so that a stop loses nothing.

## Code that doesn't crash the game

- Prefer `Hook.Before` / `Hook.After`. `Hook.Install` is for speed: catch every exception, and never call the original directly if it can
  throw. A game exception that jumps over C# code crashes .NET minutes later, somewhere else.
- Hooks don't see calls that the game's code makes directly. If one never runs, hook what Unity calls: `Start`, `Update`, `Awake`.
- Do nothing heavy in `OnLoad`. Register and hook there; make objects when the game is running.
- A game object you keep in a field needs a `GcHandle`. Objects die with their scene, so check they are alive.
- Many values are read only once, as the object starts. If setting one does nothing, set it in a `Hook.Before` on its `Start`.
- Changing an item definition or a static field changes it for every such item. Put it back.
- Files and texts from outside go through `VendoText.Plain`. Wrap risky parts so one failure doesn't stop the rest.

## Tests that tell the truth

- Compare with a control: shoot the friendly **and** the hostile Sosig; measure before **and** after.
- Wait between steps (`GameLoop.After`); much happens a frame or more later. Clean up what you spawn.
- A failed check has three possible causes: the code, the test, or a wrong idea of the game. Find out which before changing anything.
  Never loosen a check just to make it pass.
- Simulated hands don't grip, and clicks only reach what is visible on the screen. Say so when that limits a result.
- A difference must be bigger than the noise. Times are counted in whole frames (about 0.011 s), so 0.056 s against 0.067 s is one frame. Repeat
  it, or slow the thing down: `GameGuns.SetFireRate(gun, 0.1f)` made the same difference 0.44 s against 0.76 s.
- When a test settles a guess, change its note to `tested` and correct everything that said otherwise. Do it **after** the run in which that check
  passed, not while it is going, and write only what was seen: positions 0 and 1 tried is not "0, 1, 2".
- If you change a check because you had the game wrong, it counts only once the new check has passed too.

## Style and reporting

- C# like the code around it: short, few comments, and those say why. No new helper for something used once. Match each file's layout.
- Plain words to the owner. Say what you know and what you suspect apart. Start with the result; list what failed or wasn't tested. If you were wrong, say so.
- Before stopping: tests stopped, game as it was, work committed, and `HANDOFF.md` says what is next.
