# Make your first mod

Two commands and you have a mod file.

**You need:** [the tools](install-the-tools.md)

## 1. Open PowerShell in H3Lib's folder

```powershell
cd D:\h3lib
```

## 2. Make the mod

```powershell
.\tools\new-mod.ps1 "My Mod"
```

You see:

```text
Made csharp\mymod. Build it with csharp\mymod\build.ps1, then install csharp\mymod\build\mymod.qmod.
```

- `My Mod` is the name players see.
- `mymod` is its id. No other mod may have the same one.

## 3. Build it

```powershell
.\csharp\mymod\build.ps1
```

The first time takes a few minutes. After that it takes seconds.

## Check it worked

The last line starts with `Built` and names this file:

```text
D:\h3lib\csharp\mymod\build\mymod.qmod
```

That is your mod. You install and share this one file.

## What is in the folder

| File | What it is |
|---|---|
| `src\MyMod.cs` | Your code. You change this one |
| `mod.json` | The name, version and author |
| `build.ps1` | Builds the mod |
| `MyMod.csproj` | For the build. Leave it alone |

## If it did not work

| You see | Do this |
|---|---|
| `running scripts is disabled on this system` | Type `Set-ExecutionPolicy -Scope Process Bypass`, press Enter and try again |
| `csharp\mymod is already there` | Pick another name or delete that folder |
| `Android NDK not found` | Do [step 5 of the tools](install-the-tools.md#5-tell-windows-where-the-ndk-is) again |
| Red text with `error CS` | See [My mod does not build](fix-build.md) |

## Next

[Put it in the game](put-it-in-the-game.md)
