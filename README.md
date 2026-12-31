![H3Lib: a universal modding platform for H3VR2](docs/images/banner.png)

A universal modding platform for **H3VR2**. Write a mod once and use it everywhere.

**Supports**

- [Venture](https://github.com/Villagers654/Venture)
- [RETUBED](https://github.com/TimBuckrue/RETUBED)
- Native Quest (using [Condiment](https://github.com/cyclone018/Condiment-Standalone))

**Planned**

- Official PC version

**Start here**

- [Learn to make mods](docs/learn/README.md). No experience needed
- [Functions](docs/functions.md)
- [Recipes](docs/guide/recipes.md)
- [The game's classes](docs/guide/README.md)

## Install

Download H3Lib from the [releases](https://github.com/h3lib/h3lib/releases).

**Venture**

1. Get [Holster](https://github.com/h3lib/holster) or H3VR2 Mod Manager.
2. Install `h3lib.qmod` like any other mod.

**RETUBED**

1. Open **Mods** and turn mods on.
2. Press **Install from PC** and choose the H3Lib `.zip`.
3. Put your `.qmod` mods in `app\recompdata\mods\BepInEx\plugins`.

To see that it works look at the board right of the stairs in the hub. It now has `<` and `>` buttons and a page that lists your mods.

## What it looks like

This whole mod adds a vendo app that gives you a gun:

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

This is the app you make in [your first mod](docs/learn/first-mod.md):

![The app from the first-mod guide on the vendo](docs/images/first-mod.png)

## What it can do

- [Vendo apps](docs/functions.md#vendoapp)
- [Wrist menu buttons](docs/learn/wrist-buttons.md)
- [Settings pages on the wrist menu](docs/learn/settings-page.md)
- [Messages on screen](docs/functions.md#gamemessage)
- [Change guns](docs/functions.md#gameguns)
- [Find and spawn items](docs/functions.md#gameitems)
- [Spawn Sosigs and set their skills](docs/functions.md#gamesosigs)
- [Turn weenies to your side](docs/functions.md#gameweenies)
- [Change the player](docs/functions.md#gameplayer)
- [Read the controllers](docs/functions.md#controls)
- [Change gravity and time](docs/functions.md#gameworld)
- [Your own sounds](docs/functions.md#gamesound)
- [Your own 3D models](docs/functions.md#gamemodel)
- [Your own pictures](docs/functions.md#gametexture)
- [Settings](docs/functions.md#config)
- [Saved data](docs/learn/save-data.md)
- [Work in the background with progress](docs/learn/background-work.md)
- [Tests that run in the game](docs/learn/self-test.md)
- [Hooks on the game's own code](docs/functions.md#hook)

## Get started

You need:

- Windows
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Android NDK r30](https://developer.android.com/ndk/downloads)

```powershell
git clone https://github.com/h3lib/h3lib.git
cd h3lib
.\tools\new-mod.ps1 "My Mod"
.\csharp\mymod\build.ps1 -Ndk D:\Android\android-ndk-r30
```

That makes `csharp\mymod\build\mymod.qmod`. Install it next to H3Lib and go on with [your first mod](docs/learn/first-mod.md).

## Good to know

- H3Lib is an early version and functions can still change.
- It works with Quest game versions 20261210B and 20261221A.
- Most testing was done with a simulated headset.
- It is made with a lot of help from AI (Claude). Each release is tested in the game.
- Players need H3Lib and your mod.
- An H3Lib update reaches every mod without building them again.
- [A few things work differently on RETUBED](csharp/h3lib-pc/README.md#what-differs-from-quest-for-who-makes-mods).

## What is in this repo

| | |
|---|---|
| [`csharp/H3Lib`](csharp/H3Lib/README.md) | The library in detail |
| [`csharp/h3lib-mod`](csharp/h3lib-mod/README.md) | H3Lib as a mod and its Hub Board |
| [`csharp/h3lib-pc`](csharp/h3lib-pc/README.md) | The plugin that runs H3Lib and its mods in RETUBED |
| `csharp/testr` | An example app with every control |
| `csharp/apptest`, `guidetest`, `hello-cs`, [`h3dump`](csharp/h3dump/README.md) | Test mods |
| `docs` | Guides and function list |
| `tools` | Scripts to make and test mods |
| [`h3lib`](h3lib/README.md) | The older C++ library |

## Help and contributing

- [Open an issue](https://github.com/h3lib/h3lib/issues) for bugs or ideas.
- Add your game version and the log to a bug report.
- Pull requests are welcome. Keep each to one thing and say what you tested.
- Changed something in `docs/learn`? Run `python tools/check_guide.py`. It compiles every example.
- Don't edit `csharp/H3Lib/generated` or `docs/functions.md` by hand. Scripts in `tools` make them.
- AI agents that change H3Lib should read [AGENTS.md](AGENTS.md) first. To write a mod they need [this page](docs/learn/for-ai.md).

## Licence

[MIT](LICENSE). The downloads also contain Microsoft's .NET with [its own notices](csharp/h3lib-mod/THIRD-PARTY-NOTICES.txt).

This is a fan project and isn't made by the game's developers.
