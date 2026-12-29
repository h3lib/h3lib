# Buttons on the wrist menu

The wrist menu is always with the player. Your buttons are there too.

**You will make:** a button that gives a gun and a switch for low gravity.

## 1. The code

Replace everything in `src\MyMod.cs` with this:

```csharp
using H3Game.Footlong;
using H3Game.Footlong.Content;
using H3Game.UnityEngine;
using H3Lib;
using H3Lib.Unity;

namespace MyMod;

public sealed class MyMod : Mod
{
    protected override void OnLoad()
    {
        WristMenu.Title = "My Mod";

        WristMenu.Button("Give me a gun", () =>
        {
            if (GameItems.Find("AK-74") is { } gun) GameItems.SpawnInFront(gun);
        });

        WristMenu.Switch("Low gravity", false, on => GameWorld.GravityScale = on ? 0.3f : 1);
    }
}
```

- `Title` is the heading above your buttons.
- `false` means that the switch starts off.
- `on` is true when the player switches it on.

## 2. Build and install

```powershell
.\csharp\mymod\build.ps1
```

Then [put it in the game](put-it-in-the-game.md).

## Check it worked

1. Open the wrist menu.
2. Press **Mods**.
3. Find **My Mod** and press your button.

![The page Mods on the wrist menu](images/wrist-buttons.png)

## Change it while playing

Keep a button to change it later:

```csharp
WristButton count = null!;
int pressed = 0;
count = WristMenu.Button("Press me", () => count.Label = $"Pressed {++pressed} times");
```

| | |
|---|---|
| `Label` | The text on it |
| `Visible = false` | Hides it |
| `Enabled = false` | Shows it faded. It can't be pressed |
| `ShownWhen = () => ...` | Shows it only while that is true |

Show a button only while the player holds a gun:

```csharp
WristMenu.Button("Fill my gun", () => GameGuns.FillUp(GameGuns.Held(ControllerHand.Right)!))
    .ShownWhen = () => GameGuns.Held(ControllerHand.Right) != null;
```

## If it did not work

| You see | Do this |
|---|---|
| No button **Mods** | H3Lib isn't running. See [My mod does not show up](fix-not-there.md) |
| **Mods** but not your buttons | Your mod didn't start. [Read the log](read-the-log.md) |
| It does nothing when pressed | See [Nothing happens](fix-nothing-happens.md) |

## Next

More than three buttons? Make [a settings page](settings-page.md).
