# H3Lib

A library for writing mods for the VR game H3VR2 in **C#**, with a guide to the game's classes and the mods made with it.

- Put your own app on the vendo, the game's vending machine with a screen, in a few lines: text, buttons, switches and sliders.
- Use the game's own classes by name, with their types, instead of looking them up while the game runs.
- Ready-made parts for guns, items, Sosigs, sounds, 3D models, settings and the wrist menu.

It is for the Quest/Android version of the game, 20261210B and 20261221A. This is all the code of a mod with an app that gives you a gun:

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

## Make a mod

You need Windows, the [.NET 10 SDK](https://dotnet.microsoft.com/download) and the
[Android NDK](https://developer.android.com/ndk/downloads) (r30 tested).

Get the code (`git clone https://github.com/h3lib/h3lib.git`), then in its top folder:

```powershell
.\tools\new-mod.ps1 "My Mod"
.\csharp\mymod\build.ps1 -Ndk D:\Android\android-ndk-r30
```

The first makes `csharp\mymod`, a small mod with a vendo app to change into your own. The second builds
`csharp\mymod\build\mymod.qmod`. Without `-Ndk` it uses the one in `ANDROID_NDK_HOME`.

To try it on a PC, where the game runs through Venture:

1. Close the game and install the `.qmod` with a mod manager: [Holster](https://github.com/h3lib/holster) or H3VR2 Mod Manager. Either one
   can also put a mod loader into the game, which every mod needs.
2. Start the game, go to the hub and walk up to the vendo. There is a new app, MYMOD.
3. Open it and press "Give me a gun": an AK-74 appears in front of you.

Then:

- [csharp/H3Lib](csharp/H3Lib/README.md): what a mod consists of and everything the library does: vendo apps, wrist menu, hooks, guns, Sosigs,
  sounds, 3D models, settings.
- [Recipes](docs/guide/recipes.md): how to do common things, with code.
- [The guide](docs/guide/README.md): a page with every class of the game's own code, what it is for, and what has been tested. The page isn't
  in the repo. To make it you need Python and `h3dump.json`, which the [H3Dump](csharp/h3dump/README.md) mod writes from your copy of the game.

Working on this with an AI agent? It should read [AGENTS.md](AGENTS.md) first.

## What is here

| | |
|---|---|
| `csharp/H3Lib` | The library, with typed wrappers for the game's classes in `generated/` |
| `csharp/modr-cs` | MODR: a vendo app that turns your mods on and off |
| `csharp/sandbox-vendo-cs` | Sandbox Vendo: a second hub vendo, in sandbox mode |
| `csharp/tweakr`, `csharp/timr` | TWEAKR: change mods' settings in the game. TIMR: a shot timer |
| `csharp/tunr` | TUNR: tune the gun in your hand: fire rate, bolt weight, spring, gas, recoil, ammo |
| `csharp/testr` | TESTR: every control a vendo app can have |
| `csharp/h3lib-mod` | [H3Lib as one mod that others share](csharp/h3lib-mod/README.md), new, with Hub Board: your own pages on the hub's right board |
| `csharp/apptest`, `csharp/hello-cs` | Test mods that check the library in the running game |
| `csharp/h3dump` | Dumps the game's types, for the wrappers and the guide |
| `docs/guide` | The guide and the recipes |
| `tools` | `new-mod.ps1`, `gen_wrappers.py`, `gen_guide.py`, `run-sim-test.ps1` (runs the game on Meta XR Simulator with test mods) |
| `h3lib`, `mods` | The older [C++ library](h3lib/README.md) and the C++ versions of MODR and Sandbox Vendo |

A mod is a `.qmod`: a zip of `mod.json` and an arm64 `.so`, which the mod loader loads from `early_mods`. The library is compiled into each
mod, so players need only the loader and your mod. C# and C++ mods work together in one game.

## Limits

- The build scripts are for Windows.
- The tests run on a PC, through Venture, on Meta's headset simulator.
- The wrappers have the names and types of the game's code, not what is inside its methods. The guide says which notes are tested and which
  are guesses.
- A new mod's `mod.json` says it is for 20261210B, so Holster asks before installing it on 20261221A. Change `packageVersion` to your version.
- After an update of H3Lib, build your mod again to get it.

## Help and contributing

Questions, bugs and ideas: [open an issue](https://github.com/h3lib/h3lib/issues). For a bug, add the game version and the log.

Pull requests are welcome. Keep them to one thing, say what you tested and how, and don't edit `csharp/H3Lib/generated/` by hand:
`tools/gen_wrappers.py` makes it.

## Licence

MIT, see `LICENSE`.
