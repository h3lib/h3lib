![H3Lib: a universal modding platform for H3VR2](docs/images/banner.png)

H3Lib is a universal modding platform for H3VR2. You write a mod once, in C#, and the same file runs in the Quest version and in
[RETUBED](https://github.com/TimBuckrue/RETUBED) on PC. H3Lib takes care of the hard parts: hooking into the game, finding its classes, and making
screens, menus and settings that look like the game's own.

**[Make your first mod](docs/first-mod.md)** · **[Functions](docs/functions.md)** · **[Recipes](docs/guide/recipes.md)** ·
**[The game's classes](docs/guide/README.md)**

## Playing with a mod that needs H3Lib

In the Quest version, also through Venture:

1. Get `h3lib.qmod` from the [releases](https://github.com/h3lib/h3lib/releases).
2. Install it like any other mod, with [Holster](https://github.com/h3lib/holster) or H3VR2 Mod Manager, next to the mod that needs it.
   That is the H3VR2 Mod Manager for `.qmod` files; the app of the same name for the Quest only takes `.h3mod`.

In RETUBED: get `H3Lib-H3Lib-<version>.zip` from the same place, and on RETUBED's **Mods** page press **Install from PC**. Put the mods' `.qmod` files in
`recompdata\mods\BepInEx\plugins`.

To see that it works, look at the board right of the stairs in the hub: it has `<` and `>` now, and a page that lists your mods.

## Where it runs

| | |
|---|---|
| **Quest version, played on a PC through Venture** | Yes: 20261210B and 20261221A |
| **RETUBED, on PC** | Yes, from H3Lib 0.16 |
| **On a Quest itself** | Made for it, not tested yet |
| **An official PC version** | Planned, once there is one |

So far this is tested with a simulated headset, except for a short time of play through Venture.

## What it looks like

A whole mod, with an app on the vendo that gives you a gun:

```csharp
using H3Lib;
using H3Lib.Unity;

namespace MyMod;

public sealed class MyMod : Mod
{
    protected override void OnLoad() => VendoApp.Register<MyApp>();
}

sealed class MyApp : VendoApp
{
    public MyApp() : base("MYAPP", new Color(0.2f, 0.6f, 0.3f)) { }

    protected override void Build(VendoPage page)
    {
        page.Title("My app");
        page.Button("Give me an AK", () => GameItems.SpawnInFront(GameItems.Find("AK74")!));
    }
}
```

An app can have text, buttons, switches, sliders, choices, text boxes and pictures. This is the one you make in
[your first mod](docs/first-mod.md):

![The app from the first-mod guide on the vendo](docs/images/first-mod.png)

## What it can do

| | |
|---|---|
| **Screens** | [Vendo apps](docs/functions.md#vendoapp), [wrist menu buttons](docs/functions.md#wristmenu), [messages](docs/functions.md#gamemessage) |
| **Guns and items** | [Guns](docs/functions.md#gameguns): shots, magazines, fire rate, recoil. [Items](docs/functions.md#gameitems): find, spawn, notice what is picked up |
| **Sosigs** | [Spawn them](docs/functions.md#gamesosigs), and know when one appears or dies |
| **Player and world** | [Health, speed and effects](docs/functions.md#gameplayer), [buttons and vibration](docs/functions.md#controls), [gravity, slow motion and scenes](docs/functions.md#gameworld) |
| **Your own files** | [Sounds](docs/functions.md#gamesound), [3D models](docs/functions.md#gamemodel), [pictures](docs/functions.md#gametexture), [settings](docs/functions.md#config), [saved data](docs/functions.md#savedata) |
| **Everything else** | [Hooks](docs/functions.md#hook) on the game's methods, and its own classes by name, with their types |

## Get started

You need Windows, the [.NET 10 SDK](https://dotnet.microsoft.com/download) and the
[Android NDK](https://developer.android.com/ndk/downloads) (r30).

```powershell
git clone https://github.com/h3lib/h3lib.git
cd h3lib
.\tools\new-mod.ps1 "My Mod"
.\csharp\mymod\build.ps1 -Ndk D:\Android\android-ndk-r30
```

That gives you `csharp\mymod\build\mymod.qmod`. Install it together with `h3lib.qmod` from the
[releases](https://github.com/h3lib/h3lib/releases), with a mod manager such as [Holster](https://github.com/h3lib/holster) or H3VR2 Mod Manager.
[Your first mod](docs/first-mod.md) goes on from there.

## Good to know

- H3Lib is in development, so functions can still change.
- A few things are only for Quest, such as the fastest kind of hook and `.ktx` pictures. [What differs](csharp/h3lib-pc/README.md#what-differs-from-quest-for-who-makes-mods).
- H3Lib is a mod itself, and all mods made with it share it. Players need a mod loader, H3Lib and your mod. A fix in H3Lib reaches every mod
  without building them again.
- C# and C++ mods work together in one game.

## What is in this repo

| | |
|---|---|
| [`csharp/H3Lib`](csharp/H3Lib/README.md) | The library, explained in detail |
| [`csharp/h3lib-mod`](csharp/h3lib-mod/README.md) | H3Lib as the mod that others share, with Hub Board, where every mod can have a page |
| [`csharp/h3lib-pc`](csharp/h3lib-pc/README.md) | The plugin that runs H3Lib and its mods in RETUBED |
| `csharp/testr` | An app with every control, as an example |
| `csharp/apptest`, `hello-cs`, [`h3dump`](csharp/h3dump/README.md) | Test mods, and the one that reads the game's types |
| `docs` | The first-mod guide, functions, recipes and notes on the game's classes |
| `tools` | Scripts that make, build and test mods |
| [`h3lib`](h3lib/README.md) | The older C++ library |

## Help and contributing

Questions, bugs and ideas: [open an issue](https://github.com/h3lib/h3lib/issues). For a bug, add your game version and the log.

Pull requests are welcome. Keep each to one thing and say what you tested. Don't edit `csharp/H3Lib/generated` or `docs/functions.md` by hand;
scripts in `tools` make them. AI agents should read [AGENTS.md](AGENTS.md) first.

## Licence

[MIT](LICENSE). `h3lib.qmod` contains .NET, which has [notices of its own](csharp/h3lib-mod/THIRD-PARTY-NOTICES.txt). Made by fans; not affiliated with the game's developers, Venture or RETUBED.
