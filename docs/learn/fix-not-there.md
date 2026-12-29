# My mod does not show up

The game starts but there is nothing of your mod. Go through these in order.

## 1. Look at the board

Go to the hub. The board is to the right of the stairs. Press `>` until you see **Mods**.

| You see | It means | Do this |
|---|---|---|
| No `<` and `>` | H3Lib isn't running | Go to step 2 |
| Your mod isn't in the list | The file isn't where the game looks | Go to step 3 |
| Your mod is grey with **off** | It is switched off | Switch it on in your mod manager |
| Your mod with a reason | It didn't start | Do what the reason says |
| Your mod without a reason | It runs | See [Nothing happens](fix-nothing-happens.md) |

## 2. H3Lib isn't running

**Venture**

- Did your mod manager add its mod loader to this game?
- Is `h3lib.qmod` installed and switched on?
- Do you start the same game as you put the mods in? You can have two versions of it.

**RETUBED**

- Are mods turned on on the page **Mods**?
- Is **H3Lib** in the list there?

## 3. The file isn't in the right place

**Venture:** drop `mymod.qmod` into your mod manager again. Look whether it says something.

**RETUBED:** it has to be in `recompdata\mods\BepInEx\plugins`. Not in a zip.

Did you build it? Look at the date of `csharp\mymod\build\mymod.qmod`.

## 4. The reasons

| It says | Do this |
|---|---|
| `Needs H3Lib ... or newer` | Get the newest `h3lib.qmod`. Do you build H3Lib yourself? Then install `csharp\h3lib-mod\build\h3lib.qmod` too |
| An exception | Your `OnLoad` failed. [Read the log](read-the-log.md) |

The usual mistake in `OnLoad` is using the player or a gun at once. They aren't there yet. See [ask for later](how-the-code-works.md#the-one-rule-ask-for-later).

## Still nothing?

Make a new mod with `new-mod.ps1` and install that one without changing it.

- It works? Then the problem is in your code.
- It doesn't? Then it is in how things are installed.

Or [ask for help](ask-for-help.md).
