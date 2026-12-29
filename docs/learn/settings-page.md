# A settings page on the wrist menu

A page of your own with switches, numbers and choices. They are remembered.

**You need:** H3Lib 0.17 or newer

**You will make:** a page that changes gravity and how fast you walk.

![The settings page on the wrist menu](images/settings-page.png)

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
        WristPage page = WristMenu.Page("My Mod");
        page.Text("Changes are saved at once.");

        page.Heading("Gravity");
        WristSwitch on = page.Switch("Change gravity", "gravity_on", false);
        WristNumber pull = page.Number("Pull", 0, 2, "gravity", 0.3f, step: 0.1f, format: v => $"{v * 100:0} %");
        pull.ShownWhen = () => on.Value;

        page.Heading("Me");
        WristChoice walk = page.Choice("Walk", ["Slow", "Normal", "Fast"], "walk", "Normal");
        page.Text(() => GameGuns.Held(ControllerHand.Right) is { } gun ? $"{GameGuns.Rounds(gun)} rounds left" : "Hold a gun.");

        GameLoop.EveryFrame(() =>
        {
            GameWorld.GravityScale = on.Value ? pull.Value : 1;
            GamePlayer.SpeedScale = walk.Value == "Slow" ? 0.5f : walk.Value == "Fast" ? 2 : 1;
        });
    }
}
```

## 2. What each part is

| You write | The player sees |
|---|---|
| `Text("...")` | A line of text |
| `Text(() => ...)` | Text that keeps itself up to date |
| `Heading("...")` | A title above rows that belong together |
| `Button` | A button |
| `Switch` | On or off |
| `Number` | A number with `-` and `+` |
| `Choice` | One of a few with `<` and `>` |

## 3. How it is remembered

Look at this line:

```csharp skip
page.Switch("Change gravity", "gravity_on", false);
```

- `"Change gravity"` is what the player reads.
- `"gravity_on"` is the name in your settings file. Never change it later or players lose their setting.
- `false` is what it is until the player changes it.

The file is `mymod.cfg`. You don't have to make it.

Leave the name out and it isn't remembered:

```csharp
WristPage page = WristMenu.Page("My Mod");
page.Switch("Just for now", false, on => Log.Info($"it is {on}"));
```

## 4. Do something when it changes

Put a function at the end:

```csharp
WristPage page = WristMenu.Page("My Mod");
page.Switch("Low gravity", "low", false, on => GameWorld.GravityScale = on ? 0.3f : 1);
page.Number("Health", 10, 100, "health", 100, v => Log.Info($"health {v}"), step: 10);
page.Choice("Speed", ["Slow", "Normal", "Fast"], "speed", "Normal", i => GamePlayer.SpeedScale = 0.5f + i * 0.5f);
```

A choice gives you its place in the list. The first one is 0.

> That function runs only when the player presses. It does not run when the game starts.
> Read `Value` when you need it, as the gravity in step 1 does.

## Check it worked

1. Open the wrist menu and press **Mods**.
2. Press **My Mod** at the top.
3. Switch **Change gravity** on. The row **Pull** appears.
4. Press `-` a few times and drop something. It falls slowly.
5. Close the game and start it again. Your settings are still there.

## If it did not work

| You see | Do this |
|---|---|
| Red text: `Page` does not exist | Your copy of H3Lib is older than 0.17 |
| A number jumps too much | Set `step` |
| A row never appears | What you wrote after `ShownWhen` is never true |
| Settings are gone after a start | You left the name out. See step 3 |

## Next

- [Messages](messages.md)
- [A test that runs in the game](self-test.md) can press these buttons for you.
