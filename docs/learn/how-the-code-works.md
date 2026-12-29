# How the code works

What the parts of a mod are, and where you write what.

## The smallest mod

```csharp
using H3Lib;

namespace MyMod;

public sealed class MyMod : Mod
{
    protected override void OnLoad()
    {
        Log.Info("Hello from my mod.");
    }
}
```

- `using H3Lib;` lets you use H3Lib's functions.
- `namespace MyMod;` is the name of your mod's code. Leave it as it is.
- `class MyMod : Mod` is your mod.
- `OnLoad` runs once while the game starts.

## The one rule: ask for later

`OnLoad` runs before there is a player or a gun. So you don't do things there. You say when they should happen:

```csharp
GameSosigs.WhenDies(sosig => Log.Info("A Sosig died."));
```

Read it as: *when a Sosig dies, do what is after the arrow*.

These words tell you when your code runs:

| Starts with | Your code runs |
|---|---|
| `When...` | each time that happens |
| `Every...` | again and again |
| `After` | once, a bit later |
| `Button`, `Switch` | when the player presses it |

## The arrow

`x => ...` is a small function without a name.

```csharp
WristMenu.Button("One thing", () => Log.Info("pressed"));

WristMenu.Button("More things", () =>
{
    Log.Info("first");
    Log.Info("second");
});
```

- `()` means that it is given nothing.
- `gun =>` means that it is given a gun.
- Use `{` and `}` for more than one line.

## Something can be missing

There is no player while a place loads. A hand can be empty. Then you get `null`, which means nothing.

Always ask first:

```csharp
WristMenu.Button("What do I hold?", () =>
{
    ItemDef? item = GameItems.Held(ControllerHand.Right);
    if (item == null)
    {
        GameMessage.Show("Your hand", "It is empty.");
        return;
    }
    GameMessage.Show("Your hand", GameItems.NameOf(item));
});
```

- The `?` in `ItemDef?` means that it can be nothing.
- `return;` stops here.

## The lines at the top

A new mod starts with these. Every example in this guide works with them:

```csharp usings
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using H3Game.UnityEngine;
using H3Lib;
using H3Lib.Unity;
```

## How to read an example

- An example that starts with `using` is a **whole file**. Replace everything in `src\MyMod.cs` with it.
- A shorter one goes **inside `OnLoad`**, unless the page says otherwise.

Is your mod's name not My Mod? Then keep the `namespace` and `class` names from your own file.

## Next

[Read the log](read-the-log.md)
