# Share your mod

From your PC to other players.

## 1. Build the last one

1. Raise `version` in `mod.json`. See [Names and versions](names-and-versions.md).
2. Build it:

```powershell
.\csharp\mymod\build.ps1
```

3. [Try that file](try-by-hand.md). Not the one from yesterday.

## 2. What you share

One file: `csharp\mymod\build\mymod.qmod`.

It works on Venture and RETUBED. You don't need two.

Don't put `h3lib.qmod` in it. Send players to the [H3Lib releases](https://github.com/h3lib/h3lib/releases). Then they always get the newest one.

## 3. Put it on GitHub

1. Make an account on [GitHub](https://github.com/).
2. Make a new repository with your mod's name.
3. Put your mod's folder in it. Not the folders `build`, `bin` and `obj`.
4. Press **Releases** and then **Create a new release**.
5. Type your version as the tag, such as `v0.1.0`.
6. Drop `mymod.qmod` into it and publish.

## 4. What to write

Copy this and fill it in:

```text
# My Mod

Gives you a gun from the wrist menu.

You need
- H3Lib 0.17 or newer: https://github.com/h3lib/h3lib/releases

Install
- Venture: drop mymod.qmod into Holster
- RETUBED: copy mymod.qmod to recompdata\mods\BepInEx\plugins

Tested on
- Venture with game 20261221A

Does not work yet
- ...
```

A picture or a short video helps more than text.

## Before you press publish

- Is everything in it yours to share? That goes for sounds, models and pictures too.
- No files of the game in it.
- No passwords or names in your code.

## If players have trouble

| They say | You say |
|---|---|
| Nothing happens | Do you have H3Lib? Look at the page **Mods** on the board in the hub |
| `Needs H3Lib` | Get the newest H3Lib |
| It crashes | Can you send me the log? See [Read the log](read-the-log.md) |

## Next

Make another one. [Back to the start](README.md)
