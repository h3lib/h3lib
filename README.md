# H3Lib

A library for writing H3VR2 mods in **C#** (Quest/Android, Unity 6 il2cpp, game versions 20261210B and 20261221A), with a guide to the game's
classes and the mods made with it.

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

```powershell
.\tools\new-mod.ps1 "My Mod"
.\csharp\mymod\build.ps1 -Ndk D:\Android\android-ndk-r30
```

The first makes `csharp\mymod`, a small mod with a vendo app to change into your own. The second builds
`csharp\mymod\build\mymod.qmod`, which H3MP2's loader loads. Without `-Ndk` it uses the one in `ANDROID_NDK_HOME`.

Then:

- [csharp/H3Lib](csharp/H3Lib/README.md): what a mod consists of and everything the library does: vendo apps, wrist menu, hooks, guns, Sosigs,
  sounds, 3D models, settings.
- [Recipes](docs/guide/recipes.md): how to do common things, with code.
- [The guide](docs/guide/README.md): a page with every class of the game's own code, what it is for, and what has been tested.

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
| `csharp/hubboard` | Hub Board: your own pages on the hub's right board (a debug mod) |
| `csharp/apptest`, `csharp/hello-cs` | Test mods that check the library in the running game |
| `csharp/h3dump` | Dumps the game's types, for the wrappers and the guide |
| `docs/guide` | The guide and the recipes |
| `tools` | `new-mod.ps1`, `gen_wrappers.py`, `gen_guide.py`, `run-sim-test.ps1` (runs the game on Meta XR Simulator with test mods) |
| `h3lib`, `mods` | The older [C++ library](h3lib/README.md) and the C++ versions of MODR and Sandbox Vendo |

A mod is a `.qmod`: a zip of `mod.json` and an arm64 `.so`, loaded from `early_mods` by H3MP2's loader. The library is compiled into each
mod, so there is nothing else to install. C# and C++ mods work together in one game.

## Licence

MIT, see `LICENSE`.
