# Instructions for AI agents

H3Lib: a C# library for H3VR2 mods, compiled with NativeAOT to an arm64 `.so` that runs inside the game (Unity 6, il2cpp).
Read this whole file first. On the owner's PC also read `HANDOFF.md` (not on GitHub): current state and past mistakes.

## Rules that are never broken

1. **Never push, publish or install into the owner's game without their yes.** `HANDOFF.md` says how to push; never push that file.
2. **Never run the game while the owner plays.** Don't close their Venture; ask. Stop only processes you started.
3. **After every test run the save, mods and settings must be as before.** `tools/test-run.ps1` does it and prints it. Read those lines.
4. Never touch passwords or one-time codes. Leave untracked files you didn't make alone, and don't commit them: use `git add <file>`, not `git add .`.
5. **Never claim what you didn't see.** "It builds" is not "it works". Say which was checked: built, run in the simulator, or tried by hand.
6. Don't edit `csharp/H3Lib/generated/`; it comes from `tools/gen_wrappers.py`.

## How to work, step by step

1. `git status`, `git log --oneline -5`. Make a branch.
2. Find something similar that already works and copy its shape. Look in `docs/guide/recipes.md`, `csharp/H3Lib/README.md`, then `csharp/apptest/src`.
3. Look up every game class and member before using it (next section). **Never guess a name or a signature.**
4. Make the smallest change that does the job. One thing at a time.
5. Build. Fix the first error first; later ones are often caused by it.
6. Add a check to `csharp/apptest` that would fail without your change, and run it in the game.
7. Read the log, not only the last line. Look at the pictures if it is something to see.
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
.\tools\test-run.ps1 -Run 156 -Cfg 'damage=on' -Limit 280       # the whole suite, in the hub; about 3 minutes
.\tools\test-run.ps1 -Run 157 -Extra D:\H3VR2\csharp\testr -Press 'TESTR|Press me'
python tools\gen_guide.py metadata\h3dump.json                  # after changing notes
```

- Changing `csharp/H3Lib` changes nothing until each mod is **built again**: the library is compiled into it.
- Run tests in the background and wait for the end. Use a new run number each time; the logs are your evidence.
- Good: `app test done, 0 failed`, and `True` for every "matches backup", "same" and "save is as before".
- `app test done` never appeared: look for `load failed`, `signal 6` or `Fatal` in the log, and at the last line your mod wrote.
- Errors with "on purpose" in them are part of the tests.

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
- When a test settles a guess, change its note to `tested` and correct everything that said otherwise.

## Style and reporting

- C# like the code around it: short, few comments, and those say why. No new helper for something used once. Match each file's layout.
- Plain words to the owner. Start with the result; list what failed or wasn't tested. If you were wrong, say so.
- Before stopping: tests stopped, game as it was, work committed, and `HANDOFF.md` says what is next.
