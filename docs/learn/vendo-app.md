# An app on the vendo

The vendo is the machine with the screen in the hub. Your mod can have an app on it.

**Use this for** things with more room: lists, pictures and sliders. For a few settings a [settings page](settings-page.md) is easier.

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
    protected override void OnLoad() => VendoApp.Register<MyModApp>();
}

public sealed class MyModApp : VendoApp
{
    public MyModApp() : base("MYMOD", new Color(0.2f, 0.55f, 0.35f)) { }

    protected override void Build(VendoPage page)
    {
        page.Title("My mod");
        VendoText status = page.Text("Nothing given yet.");

        VendoGroup row = page.Row();
        row.Button("Give me a gun", () => Give("AK-74"));
        row.Button("Heal me", () => GamePlayer.Heal());

        page.Toggle("Low gravity", "low_gravity", false, on => GameWorld.GravityScale = on ? 0.3f : 1);
        page.Slider("How many", 1, 5, "count", 1, whole: true);

        void Give(string name)
        {
            if (GameItems.Find(name) is not { } item) return;
            int count = Settings.GetInt("count", 1);
            for (int i = 0; i < count; i++) GameItems.SpawnInFront(item, 0.4f + i * 0.1f);
            status.Text = $"Given: {count}.";
        }
    }
}
```

- `"MYMOD"` is the name on the home screen. No other mod may use it.
- The three numbers are red, green and blue from 0 to 1.
- `Build` fills the page from the top down.
- `Settings` has what the player chose.

## Check it worked

Walk to the vendo in the hub and open **MYMOD**.

![The app of this page](images/vendo-app.png)

## What you can put on a page

| You write | The player sees |
|---|---|
| `Title`, `Text` | Text |
| `Button` | A button |
| `Toggle` | An on/off switch |
| `Slider` | A number to drag |
| `Choice` | One of a few |
| `Input` | A text with a keyboard |
| `Image` | A picture |
| `Row` | Things side by side |
| `Grid` | Things in lines and columns |
| `Card` | A coloured panel |

## A second page

```csharp build
VendoPage more = NewPage("More");
more.Text("This is the second page.");
page.Button("More...", () => Show(more));
```

It has a Back button by itself.

## Your own picture on the home screen

1. Make a PNG of 512 x 128. White on transparent.
2. Save it as `icons\MYMOD.png` in your mod's folder.
3. Build again.

Without one the game shows the name in block letters.

## If it did not work

| You see | Do this |
|---|---|
| The app isn't there | Two mods can't have an app of the same name. Try another name |
| The app is empty | `Build` failed. [Read the log](read-the-log.md) |
| A setting isn't remembered | Give it a name as in `"low_gravity"` |

## Next

[TESTR](../../csharp/testr) is an example app with every control.
