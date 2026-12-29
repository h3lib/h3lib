# Read the log

The log is a text file. The game writes down what happens, and your mod can too.

## 1. Write a line

```csharp
WristMenu.Button("Say something", () => Log.Info("the button was pressed"));
```

| Function | For |
|---|---|
| `Log.Info("...")` | anything you want to know |
| `Log.Warn("...")` | something odd that isn't a problem yet |
| `Log.Error("...")` | something that failed |

Put a value in the text with `$` and `{ }`:

```csharp
GameGuns.WhenFired((gun, held) => Log.Info($"{GameGuns.Rounds(gun)} rounds left"));
```

## 2. Find the file

| Game | File |
|---|---|
| Venture | `%LOCALAPPDATA%\Venture\logs\runtime-com.rustltd.h3vr2.log` |
| RETUBED | `recompdata\mods\BepInEx\LogOutput.log` in RETUBED's folder |

It is a new file each time the game starts.

## 3. Show only your mod's lines

For Venture:

```powershell
Select-String MyMod "$env:LOCALAPPDATA\Venture\logs\runtime-com.rustltd.h3vr2.log"
```

For RETUBED:

```powershell
Select-String MyMod C:\RETUBED\recompdata\mods\BepInEx\LogOutput.log
```

## Errors

When your code fails, H3Lib writes it down and the game goes on. It looks like this:

```text
[MyMod] a button: System.NullReferenceException: ...
   at MyMod.MyMod.<>c.<OnLoad>b__0_0() in D:\h3lib\csharp\mymod\src\MyMod.cs:line 14
```

- The first line says what went wrong.
- The lines below it say where. Look for the first one with your mod's name.
- RETUBED also gives the line: 14 here.
- Venture leaves that out. You only see the function: `OnLoad` here.
- `NullReferenceException` means that something was missing. See [Something can be missing](how-the-code-works.md#something-can-be-missing).

## Check it worked

1. Build and install your mod.
2. Open the wrist menu, go to **Mods** and press **Say something**.
3. Run the command of step 3. Your line is there.

## Next

You know the basics now. Pick something from [the list](README.md#things-the-player-sees).
