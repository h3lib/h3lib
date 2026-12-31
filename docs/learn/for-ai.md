# For AI assistants

Do you let an AI write your mod? Give it this page first. It works with Claude, ChatGPT and others.

**You:** copy this whole page into the chat. Then say what you want. For example: *"Make a mod with a wrist menu switch for low gravity."*

Always build what it gives you and try it in the game.

---

## What H3Lib is

- A C# library for mods for H3VR2 (Unity 6, il2cpp on Quest and Venture, Mono on RETUBED).
- It is a mod itself, `h3lib.qmod`. Other mods share it.
- One `.qmod` runs on Venture and RETUBED. Native Quest isn't tested on a headset.
- It is **not** BepInEx, MelonLoader, Harmony or UnityEngine. Don't use their classes.

## Hard rules

1. Never guess a name or a signature. Look it up in [functions.md](../functions.md) or in `csharp/H3Lib/generated/*.g.cs`.
2. One class derives from `H3Lib.Mod`. Override `OnLoad`. Nothing else starts the mod.
3. In `OnLoad` there is no player, scene or item. Register there. Do the work in `GameLoop.WhenPlayerAppears`, a button or an event.
4. The game's objects only on Unity's thread. Every H3Lib callback is on it. `GameJob` work and `GameTask.InBackground` are not.
5. Check for null: `Player.I`, `GameItems.Find`, `GameItems.Held`, `GameGuns.Held`, `GetComponent`.
6. Use `H3Game.*` for the game's classes, such as `H3Game.UnityEngine.GameObject`. There is no `UnityEngine` namespace.
7. `Vector3`, `Quaternion` and `Color` are in `H3Lib.Unity`.
8. Use `Hook.Before` and `Hook.After`. Never `Hook.Install`. It can crash the game and doesn't work on RETUBED.
9. Files go through `ModData.Combine`. Never a fixed path.
10. `async GameTask`, never `async void`. `GameTask.Seconds`, never `Thread.Sleep`.
11. Don't change the player's money, experience or save unless the player asked for it.
12. Text from files or players goes through `VendoText.Plain`.
13. Don't keep game objects in fields across scenes. They die with their scene. Ask for them again.
14. Say what you did not test.

## The smallest mod

```csharp
using H3Lib;

namespace MyMod;

public sealed class MyMod : Mod
{
    protected override void OnLoad()
    {
        WristMenu.Button("Hello", () => GameMessage.Show("My mod", "It works."));
    }
}
```

## Lines at the top that most mods need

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

With `System` and `H3Game.UnityEngine` together, `Object` is ambiguous. So is `Random` in some files: write `System.Random`.

## Commands

```powershell
.\tools\new-mod.ps1 "My Mod"           # makes csharp\mymod
.\csharp\mymod\build.ps1               # makes csharp\mymod\build\mymod.qmod
.\tools\self-test.ps1 mymod            # runs the mod's SelfTest checks in the game
```

## What to use

| Task | Use |
|---|---|
| Buttons and settings | `WristMenu.Button`, `WristMenu.Page` |
| A screen in the hub | `VendoApp` |
| A pop-up | `GameMessage.Show` |
| Items | `GameItems` |
| Guns | `GameGuns` |
| Player | `GamePlayer` |
| Gravity, time, scenes, rays | `GameWorld` |
| Sosigs | `GameSosigs` |
| Weenies, the small drones | `GameWeenies` |
| Controllers | `Controls` |
| Timers and scenes | `GameLoop` |
| Waiting | `GameTask` |
| Heavy work | `GameJob` |
| Settings | a key in `Switch`, `Number`, `Choice`, or `Config.Shared` |
| Saved data | `SaveData` |
| Sounds and models | `GameSound`, `GameModel` |
| The game's own events | `Listen...` on its objects |
| The game's own functions | `Hook.After`, `Hook.Before` |
| Tests | `SelfTest` |

## Mistakes that cost hours

| Mistake | Do this |
|---|---|
| A hook never runs | The game calls that method directly. Hook `Start`, `Update` or `Awake`, or use a `Listen...` event |
| A Unity function doesn't exist | The game was built without it. Do it another way |
| A new gun has no magazine | Wait half a second, then `GameGuns.AddMagazine` and `FillUp` |
| A change is lost in the next scene | Do it again in `WhenPlayerAppears` |
| Spawned things end up in the save | `GameItems.KeepOutOfStorage` in the hub |
| Setting a value does nothing | Many are read once at the start. Set it in a `Hook.Before` on `Start` or in `GameGuns.WhenAppears` |
| `.ktx` pictures don't show on RETUBED | Use PNG |

## Where everything is

| File | What it has |
|---|---|
| [functions.md](../functions.md) | Every public function |
| [recipes.md](../guide/recipes.md) | Short examples, with what was tested |
| [H3Lib's README](../../csharp/H3Lib/README.md) | The library in detail |
| [This guide](README.md) | A page for each task, with whole files |
| [AGENTS.md](../../AGENTS.md) | Only for changing H3Lib itself |
