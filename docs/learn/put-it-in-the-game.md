# Put it in the game

Install H3Lib once. Then install your mod.

**You need:** [your mod file](first-mod.md) `mymod.qmod`

Pick your game: [Venture](#venture), [RETUBED](#retubed) or [Quest](#quest).

## Venture

**Once:**

1. Install [Holster](https://github.com/h3lib/holster/releases). It is a mod manager.
2. Open it and pick your game on the left.
3. Let it add its mod loader to the game.
4. Download `h3lib.qmod` from the [H3Lib releases](https://github.com/h3lib/h3lib/releases).
5. Drop it into Holster's window.

**Every time you built your mod:**

1. Close the game.
2. Drop `mymod.qmod` into Holster's window.
3. Start the game.

The H3VR2 Mod Manager works too. Mods are installed the same way there.

## RETUBED

**Once:**

1. Open RETUBED and go to **Mods**.
2. Turn mods on.
3. Download the `H3Lib-H3Lib` zip from the [H3Lib releases](https://github.com/h3lib/h3lib/releases).
4. Press **Install from PC** and choose that zip.

**Every time you built your mod:**

1. Close the game.
2. Copy `mymod.qmod` to `recompdata\mods\BepInEx\plugins` in RETUBED's folder.
3. Start the game.

This does the copying for you:

```powershell
copy .\csharp\mymod\build\mymod.qmod C:\RETUBED\recompdata\mods\BepInEx\plugins
```

## Quest

Not tested on a headset yet. Mods are made for it but nobody has run them there.

## Check it worked

1. Go to the hub.
2. Look at the board to the right of the stairs.
3. Press `>` until you see the page **Mods**. Your mod is in the list.
4. Walk to the vendo. That is the machine with the screen.
5. Open **MYMOD** and press **Give me a gun**.

An AK-74 appears in front of you.

![The app of a new mod on the vendo](images/new-mod.png)

## If it did not work

| You see | Do this |
|---|---|
| No page **Mods** on the board | H3Lib isn't running. Do the steps under **Once** again |
| Your mod is in the list with a reason next to it | Do what the reason says. `Needs H3Lib` means that you need a newer H3Lib |
| Your mod isn't in the list | See [My mod does not show up](fix-not-there.md) |
| Holster says it is for another game version | Change `packageVersion` in `mod.json` to your game's version and build again |

## Next

[Change it](change-it.md)
