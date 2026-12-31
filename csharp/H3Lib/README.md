# H3Lib (C#) 0.17

New here? Start with [the guide for beginners](../../docs/learn/README.md). There is also a [list of all functions](../../docs/functions.md), the
[recipes](../../docs/guide/recipes.md) and the [guide to the game's classes](../../docs/guide/README.md).

The library for writing H3VR2 mods, in C#: vendo apps, menus, hooks, logging and settings, and typed
wrappers for every class of the game's own code, generated from its metadata, so game code reads like C#:

```csharp
using VendOS = H3Game.Footlong.VendOS.VendOS;

var vendos = new VendOS(self);
if (vendos.InHubMode && vendos.Vendo?.SpawnShelfExtended == false)
    vendos.Vendo.transform.position += Vector3.up;
```

A mod is a small DLL in an arm64 Android `.so` that exports `setup`/`load`/`late_load`, so the mod loader loads it like a
C++ mod. The library and .NET are in the mod H3Lib, which all of them share: see [h3lib-mod](../h3lib-mod/README.md).

The older way still works: without `-Shared` in the mod's `build.ps1`, .NET NativeAOT compiles the library and a small runtime
(about 1 MB) into the mod, which then doesn't need the mod H3Lib. Such a mod has no page on Hub Board, shares nothing with others,
and must be built again to get a newer H3Lib. The mods in this repo that were there first are still built like that.

Tested on 2026-12-22 on the XR simulator (game 20261210B): two C# mods and C++ MODR in one game,
hooks chained across all three, and the C# Sandbox Vendo and MODR, written on the generated wrappers, with
logs that match the C++ ones.

## A mod

The quick way, which makes `csharp\mymod` with a vendo app: a button that gives you a gun,
a switch to be told what you pick up, and a slider:

```powershell
.\tools\new-mod.ps1 "My Mod"
.\csharp\mymod\build.ps1
```

`-Id`, `-App`, `-Author` and `-Description` change what it fills in. What a mod consists of:

```
mymod/
  mod.json          id, version, name...; modFiles must be ["lib<id>.so"]
  MyMod.csproj
  build.ps1
  src/MyMod.cs
```

`MyMod.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <RootNamespace>MyMod</RootNamespace>
    <H3ModClass>MyMod.MyMod</H3ModClass>   <!-- the Mod subclass to create -->
    <H3ModTag>MyMod</H3ModTag>             <!-- log tag; defaults to the mod id -->
  </PropertyGroup>
  <Import Project="..\H3Lib\H3Lib.targets" />
</Project>
```

`build.ps1`:

```powershell
param([string]$Ndk = $env:ANDROID_NDK_HOME)
& "$PSScriptRoot\..\H3Lib\build-mod.ps1" -ModDir $PSScriptRoot -Ndk $Ndk -Shared -Out build
```

`src/MyMod.cs`:

```csharp
using System;
using System.Runtime.InteropServices;
using H3Lib;
using VendOS = H3Game.Footlong.VendOS.VendOS;

namespace MyMod;

public sealed unsafe class MyMod : Mod
{
    static delegate* unmanaged<nint, nint, void> origStart;

    protected override void OnLoad()
    {
        Hook.Install(VendOS.Methods.Start,
            (delegate* unmanaged<nint, nint, void>)&StartHook, o => origStart = (delegate* unmanaged<nint, nint, void>)o);
        Log.Info("hooked VendOS.Start");
    }

    [UnmanagedCallersOnly]
    static void StartHook(nint self, nint method)
    {
        origStart(self, method);
        try
        {
            Log.Info($"vendo started, hub mode {new VendOS(self).InHubMode}");
        }
        catch (Exception e)
        {
            Log.Error("StartHook", e);
        }
    }
}
```

`.\build.ps1` writes `build\<id>.qmod`. The id and version come from `mod.json` only; the build
adds the dependency on H3Lib and writes down which class to start (`obj\H3ModEntry.g.cs`).

Examples: [hello-cs](../hello-cs) (test mod) and [testr](../testr) (an app with every control).

## The right moment

`GameLoop` runs your code on Unity's thread. Call it from anywhere, `OnLoad` included:

```csharp
protected override void OnLoad()
{
    GameLoop.WhenPlayerAppears(player => player.ListenOnTakeDamage(d => ...));   // each new player object
    GameLoop.WhenSceneChanges(scene => Log.Info($"now in {scene.Name}"));        // "Start Screen", "Hub", ...
    GameLoop.EveryFrame(() => ...);
    GameTimer t = GameLoop.Every(5, () => ...);   // seconds of game time; t.Stop() ends it
    GameLoop.After(2, () => ...);                 // once
    GameLoop.Run(() => ...);                      // once, in the next frame
}
```

It needs a player to be there, which is so in the start screen and the hub. The scene is the game's
`SceneDef`; Unity's own name for a scene is only a code.

## Controllers

```csharp
Controls.WhenPressed(ControllerHand.Left, ControllerButton.Primary, () => ...);   // X; from OnLoad too
Controls.WhenReleased(...);
Controls.IsHeld(hand, button);  Controls.Stick(hand);  Controls.Trigger(hand);  Controls.Grip(hand);
Controls.Buzz(hand, 0.5f, 0.1f);   // vibration: strength 0-1, seconds
```

Primary is A or X, Secondary B or Y. The game still does its own thing with a button. Tested with
simulated presses, not yet with real controllers.

## The game's managers

The game has one object each of `Player`, `Items`, `Gravity`, `InventoryManager`, `Input` and 42 more. Get it
with `Player.I`, on Unity's thread; it is null while there is none.

## Messages to the player

```csharp
GameMessage.Show("Low ammo", "Only 5 rounds left.");
```

shows the game's own pop-up near the player, wherever they are, in capitals like all of them. Messages
wait for each other and stay a few seconds. Nothing is saved. Call it from any thread; `fanfare: true` adds
the winning sound (not tried yet).

## Game events

The wrappers have a `Listen` method for every event of the game whose arguments they can read, and for
fields the game uses like events (234 in `Footlong.dll`):

```csharp
player.ListenOnTakeDamage(damage => Log.Info($"ouch, {damage.amount}"));
magazineWell.ListenOnMagazineInsert(magazine => ...);
Footlong.Pause.ListenGamePaused(() => ...);

GameListener grab = gun.ListenOnGrab(hand => ...);
grab.Stop();
```

They belong to one object: listen on each gun you care about. Call them on Unity's thread. An exception
in your function is logged and doesn't stop other listeners. For the player, use `WhenPlayerAppears` above:
the hub has another player object than the start screen.

Some events ask for a value that you may change:

```csharp
gravity.ListenModifyPlayerGravity(g => g.Value *= 0.5f);
Footlong.Sosig.ListenModifySpeedGlobal(speed => speed.Value *= 2);   // every Sosig
```

## Items

On Unity's thread (a button of a vendo app, a hook, any `GameLoop` function):

```csharp
ItemDef? ak = GameItems.Find("AK-74");               // also by the game's own name, AK74, or by id
var guns = GameItems.With<ItemFirearmDef>();         // or GameItems.All: 944 in game 20261210B
GameItems.SpawnInFront(ak!);                         // or Spawn(item, position)

ItemDef? held = GameItems.Held(ControllerHand.Right);
ItemDef? what = GameItems.Of(someGameObject);        // which item it is, or is a part of

GameItems.WhenPickedUp((thing, hand) => ...);        // and WhenDropped; these two from OnLoad too
```

`thing` is what the hand holds, which can be a part of a gun (`GameGuns.Of(thing)` is the gun, also when a magazine is in it) or
no item at all, such as a door handle (`GameItems.Of(thing)` is null).

A gun's own `_itemDef` is empty; use `GameItems.Of`. Spawning isn't tried in multiplayer: other players may
not see the item.

In the hub, `GameItems.KeepOutOfStorage(thing)` keeps what you spawned out of the player's storage and save.

## Sosigs and other content

```csharp
GameSosigs.WhenAppears(sosig => ...);     // spawned or placed; these two from OnLoad too
GameSosigs.WhenDies(sosig => ...);
SosigProfile? who = GameSosigs.Find("Greydog");      // GameSosigs.Profiles has all 50
Sosig? s = GameSosigs.Spawn(who!, position, AIManager_Team.Hostile, facing: GamePlayer.Position - position);
foreach (Sosig here in GameSosigs.All) ...           // a new one joins in the next frame
GameListener tough = GameSosigs.SetSkill(s!, SosigStats.Grit, 10);   // or give a SosigProfile, for all of a kind; Stop() undoes it
```

Weenies are the small drones:

```csharp
GameWeenies.WhenAppears(weenie => ...);   // and WhenDies; from OnLoad too
Weenie? w = GameWeenies.Spawn(GameWeenies.Kinds.First(), position, AIManager_Team.Hostile);
GameWeenies.SetTeam(w!, AIManager_Team.Friendly);     // changes sides
GameWeenies.HelpPlayer(w!);                          // a healer, shield, ammo or juicer one works for the player
GameWeenies.SetHealth(w!, 500);
GameWeenies.SetSpeed(w!, 2);                          // twice its normal speed
```

`GameContent.All<SceneDef>()` lists any other kind of content the game defines, and
`GameContent.Find<SceneDef>("extref://footlong.base/SceneDef_Hub")` gets one by id.

## Guns

```csharp
GameGuns.WhenFired((gun, held) => ...);              // every shot of any gun; from OnLoad too
GameGuns.WhenAppears(gun => ...);                    // each new gun, at most 40 frames late; from OnLoad too
GameGuns.WhenMagazineIn((gun, magazine) => ...);     // it clicked into place; WhenMagazineOut: it is out
FirearmBase? gun = GameGuns.Held(ControllerHand.Right);
GameGuns.AddMagazine(gun);  GameGuns.FillUp(gun);    // doesn't cock it: gun.SetHammerCocked(true)
GameGuns.Rack(gun);         // works the bolt: loads a round and cocks it, a moment later
GameGuns.SetInfiniteAmmo(gun, true);                 // refills after every shot
GameGuns.SetFireRate(gun, 2);  GameGuns.SetRecoil(gun, 0.5f);  GameGuns.SetMode(gun, FireMode.FullAuto);
GameGuns.SetBoltMass(gun, 0.5f);  GameGuns.SetSpring(gun, 2);  GameGuns.SetGas(gun, 0);
GameGuns.Restore(gun);                               // as it was
```

A gun in a closed locker or on the hub's belt is switched off, and "appears" when it is first switched on. Later it doesn't
again. The magazine a new gun comes with isn't told about, nor rounds put in one by one.

A light bolt cycles faster, a heavy one slower, a stiff spring closes faster, and without gas the bolt of a gas-operated gun
stays shut. All of these are compared to the gun's own, and return false for a gun without that part.
`Has...`, `FireRate`, `BoltMass` and so on only know what your own mod changed.

`Rounds`, `Round`, `IsLoaded`, `Mode` and `Modes` tell what it is like now. `SetRecoil` sets the game's number, but
whether it feels right hasn't been tried: the simulator's hands don't grip.

## The player and the world

```csharp
GamePlayer.WhenHurt(...);  GamePlayer.WhenDies(...);
GamePlayer.Invincible = true;  GamePlayer.SpeedScale = 2;  GamePlayer.Teleport(position);
GameWorld.GravityScale = 0.3f;  GameWorld.SlowMotion(0.3f, 5);
var hit = GameWorld.PointingAt(ControllerHand.Right);   // also LookingAt, Ray, Near
```

`GamePlayer.AddEffect(PlayerEffect.LowGravity, 10, 0.5f)` gives a power-up's effect: also `InfiniteAmmo`, `Ghost`,
`QuadDamage`, `Healing`, `DamageResist` and `MuscleMeat`. They start and end as they should, but only low gravity was
seen to do its work.

`GiveMoney`, `TakeMoney`, `GiveExperience`, `Hurt` and dying change the player's **save**. Money and
experience are not tested in the game.

`GameWorld.LoadScene(GameWorld.FindScene("Indoor Range")!)` goes to another scene, with what the
player wears and has on the sling, also from the hub into the sandbox, which the game itself doesn't allow. With
`keepItems: false` they get that place's usual gear, and their own back in the hub. The Facility needs such a run, or it is empty:
`GameWorld.StartFacility(level, seed)` starts one as free play does, and `Facility.I?.State` says when it is ready.

## The wrist menu

```csharp
WristMenu.Title = "My Mod";                                   // from OnLoad, once each
WristMenu.Button("Give me an AK", () => GameItems.SpawnInFront(GameItems.Find("AK74")!));
WristSwitch god = WristMenu.Switch("God mode", "god_mode", false);   // remembered in <mod id>.cfg
WristMenu.Switch("Low gravity", false, on => GameWorld.GravityScale = on ? 0.3f : 1);
```

They are on a "Mods" page that all mods share. Items have `Label`, `Visible` and `Enabled`.

More than a few? Give the mod a page of its own. Its button is at the top of the page Mods:

```csharp
WristPage page = WristMenu.Page("My Mod");
page.Heading("Gravity");
WristSwitch on = page.Switch("Change gravity", "gravity_on", false);                // these three remember themselves
WristNumber pull = page.Number("Pull", 0, 2, "gravity", 0.3f, step: 0.1f, format: v => $"{v * 100:0} %");
pull.ShownWhen = () => on.Value;                                                    // asked every frame while the menu is open
page.Choice("Walk", ["Slow", "Normal", "Fast"], "walk", "Normal", i => ...);
page.Text(() => $"{kills} so far");                                                 // asked twice a second
```

New in 0.17.

## A page in the hub

```csharp
ModPages.Add("My Mod", "Hold a gun and press <b>A</b>.");                // from OnLoad
ModPages.Add("Kills", () => $"Sosigs killed: <b>{kills}</b>");           // asked again while somebody is near
```

For reading only, on [Hub Board](../h3lib-mod/README.md#hub-board), so only in a mod that shares H3Lib; in others it does nothing. New
in 0.14 and may still change.

## Your own models

```csharp
static readonly GameModel crate = GameModel.BuiltIn("crate");   // models/crate.obj, with its .mtl and pictures
crate.Fit(0.3f);                                                // longest side in metres
crate.PlaceInFront();   crate.Place(position, rotation, solid: true);
crate.SpawnGrabbable(position);                                 // an item that looks like it
GameModel ball = GameModel.Ball(0.1f, new Color(1, 0, 0));      // also Box, Cylinder, and AddPart to build one
```

The `.mtl` can name a normal map (`norm` or `map_Bump`), roughness (`map_Pr`) and metal (`map_Pm`) as well; the last two can be one picture, as glTF has it. In code:
`part.NormalMap = GameTexture.Load(path, TextureKind.Normal)`, or `GameMaterial.SetMaps`. Pictures are PNG, JPG or `.ktx`: `python tools/ktx.py normal in.png out.ktx`
makes one that is compressed like the game's own and takes about a ninth of the memory. New in 0.15.

No transparency. Without maps, a picture's alpha is its roughness in this game. A grabbable one is still the
original item to the game, in weight, sound and probably saves; how it sits in a real hand isn't tested.
For a real item of your own, one the game knows by its own name, use the mod Toppings.

## Saving

```csharp
class Progress { public int Kills { get; set; } }      // properties only: fields aren't saved
[JsonSerializable(typeof(Progress))] partial class MyJson : JsonSerializerContext { }

static readonly SaveData<Progress> save = SaveData.Open("mymod.json", MyJson.Default.Progress);   // autosave: true if you like
save.Value.Kills++;  save.Save();
```

Your own file in `ModData`, not the player's save. A broken one is kept as `mymod.broken.json`.

## Waiting

```csharp
static async GameTask Countdown()
{
    await GameTask.Seconds(2);                         // also NextFrame, Frames, Until, All
    string text = await GameTask.InBackground(() => File.ReadAllText(path));   // nothing of the game in there
    GameObject? gun = await GameTask.For<GameObject>(Items.SpawnItemAsync(ak));
}
GameTaskRun run = GameTask.Run(Countdown, untilSceneChanges: true);   // run.Stop()
```

Use `async GameTask`, not `async void`: an exception in the latter can kill the game.

## Heavy work

```csharp
GameJob job = GameJob.Start("Counting", j => { j.Report(0.3f, "numbers"); ... }, onDone: () => ..., onFailed: e => ...);
page.Text(() => job.Status);                                                        // Counting: numbers, 30%
GameJob.Once("Unpacking", "pictures", 1, (j, folder) => ..., onDone: folder => ...);
```

The work runs next to the game, so nothing of the game in there. `onDone` and `onFailed` run on Unity's thread. `Once` does the work one time and
gives the same folder back after that, until you raise its number. New in 0.17.

## Tests of your mod

```csharp
SelfTest.Add("a gun can be filled", async t =>
{
    GameObject made = t.Spawn("AK-74");                                             // gone after the test
    await t.Seconds(1);
    FirearmBase gun = made.GetComponentInChildren<FirearmBase>(true)!;
    GameGuns.AddMagazine(gun);
    t.Check("it can be filled", GameGuns.FillUp(gun) > 0);
});
```

Players never run them. `.\tools\self-test.ps1 mymod` does, on Venture and RETUBED. New in 0.17.

## Sounds

```csharp
GameSound beep = GameSound.Load(path);
beep.Play(0.5f);   beep.PlayAt(position, near: 1, far: 50);
PlayingSound hum = beep.PlayOn(gun, loop: true);  hum.Stop();
GameSound ding = GameSound.BuiltIn("ding.wav");        // sounds/ding.wav in the mod's folder; new in 0.16
GameSound.PlayGameSound(name, position);               // names: GameSound.GameSounds
```

Your own sounds ignore the game's walls, and its volume settings too unless you multiply by `GameSound.GameVolume`.

To put yours in place of one of the game's (new in 0.16):

```csharp
GameSound.WhenGameSoundStarts(s =>
{
    if (s.Name != name) return;
    s.Silence();   // Sosigs still notice it
    ding.PlayAt(s.Position, GameSound.GameVolume);
});
```

## Hooks

```csharp
Hook.After(VendOS.Methods.Start, (VendOS os) => Log.Info($"{os.name} started"));
Hook.Before(Thing.Methods.AddRecoil, (Thing t, HookArg<float> amount) => amount.Value *= 0.5f);
Hook.Before(Thing.Methods.CanFire, (Thing t, HookCall<bool> call) => call.Skip(true));
HookListener l = Hook.After(Thing.Methods.GetDamage, (Thing t, HookCall<float> call) => call.Result *= 2);   // l.Stop()
```

The object first (not for static methods), then as many parameters as you need, then a `HookCall` if you want it.
Exceptions are logged. Take `GameList` and `GameArray` parameters as `nint`. Generic methods can't be hooked, and one
the game calls directly isn't seen (see Gotchas). `Hook.Install` is the bare version.

## Components

As in Unity: `thing.GetComponent<FirearmBase>()`, `GetComponentInChildren`, `GetComponentInParent`,
`AddComponent`; `GameObjects.All<FirearmBase>()` finds every one in the scene, which is slow.

## Setup

- .NET 10 SDK. `build-mod.ps1` expects `D:\dotnet\dotnet.exe`; pass `-Dotnet` otherwise.
- Android NDK (r30 here): `-Ndk`, `ANDROID_NDK_HOME`, or `D:\Android\android-ndk-r30`.
- The first build of `h3lib-mod` downloads .NET for Android from nuget.org (`csharp\nuget.config`), and the first one of an older mod the
  NativeAOT kind of it.

## API

| | |
|---|---|
| `Mod` | Base class. `OnSetup` (il2cpp not ready yet), `OnLoad` (find classes, install hooks), `OnLateLoad`. `Id`, `Version`. An exception out of these is logged and the mod goes inactive. |
| `Log.Info/Warn/Error(text)`, `Log.Error(what, exception)` | Android log under the mod's tag, which Venture copies into `%LOCALAPPDATA%\Venture\logs\runtime-com.rustltd.h3vr2.log`. |
| `Il2CppClass.Find(ns, name)` / `TryFind` | A game class from any assembly. `Find` throws when missing, `TryFind` returns a null class. Both log. |
| `klass.Method(name, paramTypes...)` / `TryMethod` | Non-generic method declared on that class with exactly these il2cpp parameter type names (`"System.Boolean"`, `"UnityEngine.Vector3"`). On failure logs every overload with that name. |
| `klass.Field(name)` / `TryField` | A field. |
| `klass.TypeObject`, `klass.New()`, `klass.Methods()`, `Name`, `FullName`, `Parent` | |
| `method.Call<R>(self)`, `Call<A,R>(self, a)`, `Call<A,B,R>`, `CallVoid(...)`, `CallStatic<...>`, `CallStaticVoid(...)` | Straight to the compiled code, like the game's own calls. Objects as `nint`, value types as themselves. A game exception thrown inside is not caught. |
| `method.Invoke(self, args...)` | Through `il2cpp_runtime_invoke`: game exceptions become `Il2CppException`. Objects as their pointer, value types as a pointer to the value (`Arg.Of(&v)`). Returns the result object (boxed for value types: `Il2Cpp.Unbox<T>`). Checks the argument count. |
| `field.GetObject(obj)` / `SetObject(obj, value)` | Fields holding objects (classes, strings, arrays). |
| `field.Get<T>(obj)` / `Set<T>(obj, value)` | Value-type fields. |
| `Hook.Install(method, replacement, o => orig = ...)` | Swaps the method's code pointer; hands you the old one first, to call as the original. Chains with other mods' hooks, C++ or C#. |
| `GameArray<T>`, `GameList<T>` | The game's arrays and `List<T>`s, as the wrappers give them (0.9; they were `nint` before): `foreach`, LINQ, `list[i]`, `Count`, and `Add`, `Insert`, `RemoveAt`, `Clear` for lists. They are the game's own, not copies. `array.Resized(n)` makes a longer or shorter one. |
| `GameDictionary<K, V>`, `GameSet<T>` | The same for `Dictionary` and `HashSet`: `foreach`, LINQ, `dict[key]`, `TryGetValue`, `Contains`, `Add`, `Remove`, `Clear`. |
| `GameRef<T>` | The game's `ExternalReference<T>`, how it points at items, rounds, scenes and other content by id: `vendo._chipItem.Asset`, `.RefId`, `GameRef<ItemDef>.To("extref://footlong.base/Module_CHIP")`. |
| `GameArray.Of(itemClass, values)`, `GameArray.Strings(...)` | New arrays to give the game. Old code that set an array from an `nint` needs `GameArray<T>.From(ptr, GameItem...)`. |
| `GcHandle`, `GcHandle.KeepForever(obj)` | Keep a game object alive across frames. Freeing one crashed before 0.5 (handles are pointers in Unity 6, and were cut to 32 bits). |
| `VendoApp`, `VendoApp.Register<T>()` | Your own vendo app, built from an empty page: see below. |
| `GameDelegate.UnityAction(target, action)` | A C# `Action` as a delegate the game can call, for `button.onClick!.AddListener(...)`. |
| `VendoApps.Add(vendos, new AppSpec(name, color, icon, text))` | Adds an app to a vendo: a copy of FivR with your name, colour, icon and text page. Call it from a `VendOS.Start` hook, before the original. The single steps (`CopyFivR`, `SetNameColor`, `SetTextPage`...) are public too. |
| `VendoApps.MakeSprite(w, h, pixels)` | A sprite from RGBA pixels, bottom row first, safe to use as an app icon. |
| `Il2Cpp.String(s)`, `Il2Cpp.ToManaged(str)` | Game strings to and from C#. |
| `Il2Cpp.ClassOf(obj)`, `Unbox<T>`, `ArrayData<T>`, `ArrayLength` | |
| `Config.Load(path)`, `ModData.Path`, `ModData.Combine(rel)` | `key=value` config files, same format as the C++ one. `ModData.Path` is `/sdcard/ModData/com.rustltd.h3vr2`. |

### Vendo apps

```csharp
sealed class MyApp : VendoApp
{
    public MyApp() : base("MYAPP", new Color(0.2f, 0.6f, 0.3f)) { }

    protected override void Build(VendoPage page)
    {
        page.Title("My app");
        VendoText status = page.Text("Not pressed yet.");
        page.Button("Press me", () => status.Text = "Pressed.");
    }
}

protected override void OnLoad() => VendoApp.Register<MyApp>();   // in the mod class
```

Every vendo gets its own instance, except the settings panel in the first room of a new save: that is a `VendOS` in hub mode too,
but has no FivR app. The launcher icon is the name in block letters unless you override
`MakeIcon` (`VendoIcon.FromFile` loads a PNG). Exceptions in your code are logged. `Open()` shows the
app. Unlike `VendoApps.Add`, nothing is copied from FivR.

A page is 512 x 230 units, fills from the top down and scrolls when it is too full. On a page, row or grid:

| Call | Gives |
|---|---|
| `Title(text)`, `Text(text, size)` | Rich text that wraps; change it later through `.Text` |
| `Button(label, onClick)` | `.Label`, `.Enabled`, `.TextSize`, `.Color`; width and height can be given too |
| `Toggle(label, value, onChange)` | An on/off switch |
| `Slider(label, min, max, value, onChange, whole)` | A number, shown next to the label |
| `Choice(label, options, index, onChange)` | One of a few names |
| `Input(label, text, onChange)` | A text, changed with a keyboard on the vendo |
| `Image(sprite, width, height)`, `Space(height)` | |
| `Row()`, `Grid()` | Containers: side by side, or as many as fit per line |
| `Card(color)` | A row on a coloured panel as wide as the page. `.Background` recolours it, and `page.Background` a whole page |

Everything has `.Visible`. Setting a control's value from code does not run its `onChange`.

**Saved settings.** Give a control a key and a default instead of a value, and it loads and saves itself
in `<ModData>/<app name>.cfg` and stays the same on every vendo. Read it anywhere with the app's `Settings`:

```csharp
page.Toggle("Infinite ammo", "infinite_ammo", false);
...
if (Config.Shared(ModData.Combine("myapp.cfg")).GetBool("infinite_ammo", false)) ...
```

`Config.Shared` notices within a second when something else, such as the mod TWEAKR, changes the file,
as long as you call it each time instead of keeping what it returns.

**More pages.** `VendoPage more = NewPage("More");` in `Build` makes one with a heading and a Back
button; `Show(more)` opens it. Pages are in the vendo's own history, so its Back and Forward buttons go
through them too. Opening the app from the home screen starts at the first page.
`more.Shown += () => ...` runs each time the player gets to a page, by any button: refresh it there.

**Typing.** `AskText("Name", text, typed => ...)` in an app opens the keyboard that `Input` uses.
Put text from a file or a player through `VendoText.Plain` before showing it, so `<` isn't read as a tag.

**Icon.** Put a 512 x 128 PNG, white on transparent, in the mod's folder as `icons/<app name>.png` and the
build puts it into the mod. Without one, the launcher shows the name in block letters.
[make-icons.ps1](../../tools/make-icons.ps1) draws ours.

**Sounds.** `GameSound.Load(path).Play(0.5f)` plays a .wav, .ogg or .mp3; `GameSound.WriteTone` makes a beep.

[apptest](../apptest) uses all of this.

### Wrappers

`Il2CppObject` subclasses wrap a game object pointer with C# properties: `X.From(ptr)` (null for 0)
or `new X(ptr)`. They convert to `nint` implicitly and compare by pointer.

**Hand-written, `H3Lib.Unity`:** the Unity math structs `Vector3` (with operators), `Vector2`,
`Quaternion`, `Color`, `Color32`, `Rect`. They have the game's value layout, so they pass straight
to and from game calls.

**Generated, `H3Game.*`:** every non-generic class, struct and enum of the game's assemblies — `Footlong*`
and the Unity engine modules (`UnityEngine*`, `Unity.InputSystem`, `Unity.TextMeshPro`), plus the structs they use
from other assemblies (6840 types in all) — in namespace
`H3Game.<game namespace>`; nested classes are flattened to `Outer_Inner`. So `Footlong.Vendo` is
`H3Game.Footlong.Vendo`, `Footlong.VendOS.VendOS` is `H3Game.Footlong.VendOS.VendOS` (an alias,
`using VendOS = H3Game.Footlong.VendOS.VendOS;`, reads best), and Unity's own classes are
`H3Game.UnityEngine.Object`, `.GameObject`, `.Component`, `.Behaviour`, `.MonoBehaviour`,
`.Transform`, `.Camera`, `.Physics`, `.Rigidbody`, `.Renderer`, `.Material`, `.Canvas`, `.Button`,
`.RectTransform`, `H3Game.UnityEngine.UI.*`, `H3Game.UnityEngine.InputSystem.*`, ... (`using
UnityEngine = H3Game.UnityEngine;` reads best). Each wrapper derives from its game parent's wrapper
and has:

| | |
|---|---|
| properties | the game's properties, and its fields (private ones too, under their own names: `vendo._vendOS`) |
| methods | the game's methods, static ones as static |
| `Methods.<name>` | each method's `Il2CppMethod`, for `Hook.Install` (overloads: `Name_1`, ...) |
| `GameClass`, `From(ptr)` | |

Calls go through `il2cpp_runtime_invoke`, so a game exception becomes an `Il2CppException` you can
catch, and virtual methods run the object's override. Each method or field is looked up the first
time it's used. Types: primitives and the game's enums as themselves, `string`, the Unity math
structs above, generated structs, wrapped classes as their wrapper, any other object as `nint`. Wrapper-typed
properties and returns are nullable (`Transform?`); add `!` where you know it is not null. Members
using anything else (pointers, generic structs such as `Nullable<T>`, generic parameters, by-ref
returns) are left out: about 1500 methods, 700 fields and 200 properties across all generated types. Unused
wrappers are trimmed from the `.so`; a mod stays about 1 MB.

**Structs** have the game's exact size and field offsets, with the game's field names, and their own
properties and methods. A field the wrappers can't express is left out, but its bytes are kept.

**By-ref parameters** (`ref` and `out` alike: il2cpp's metadata doesn't tell them apart) are C# `ref`
parameters, so give the variable a value first:

```csharp
UnityEngine.RaycastHit hit = default;
if (UnityEngine.Physics.Raycast(from, direction, ref hit))
    Log.Info($"{hit.collider?.name} at {hit.point}");
```

A struct property returns a copy, as in any C#: change the copy and assign it back
(`var t = vendo.soundCooldown; t.resetTime = 1; vendo.soundCooldown = t;`).

### Regenerating (after a game update)

1. Build `csharp/h3dump` and run it on the new version, for example
   `tools/test-version.ps1 -Game 200609-29392968997050072 -Run 180 -Install D:\H3VR2\csharp\h3dump\build\h3dump.qmod -StopOn 'classes to ' -Keep h3dump.json`
   (it dumps at the start screen, no input needed; about 40 s, 47 MB). It needs Holster's mod loader in that copy of the game.
2. Keep the old `metadata/h3dump.json` under its version's name and put `test-backup/run180-h3dump.json` in its place (neither is in git).
   `python tools/compare_dumps.py <old> <new>` lists what is gone, new or different.
3. `python tools/gen_wrappers.py metadata/h3dump.json csharp/H3Lib/generated` (by default prefixes
   `Footlong`, `UnityEngine` and `Unity.InputSystem`; other assemblies: add prefixes, e.g.
   `Unity.TextMeshPro Unity.Entities`).
4. `D:\dotnet\dotnet run --project tools/check-structs -c Release -- metadata/h3dump.json` checks the
   C# size of every struct against the game's, on the PC, in a few seconds.
5. Build every mod: what a mod uses and the game no longer has is a compile error. Then run the whole test suite on the new version with
   `test-version.ps1`, and on the old one with `test-run.ps1`.

The wrappers are from **20261221A**, and mods built with them also work in 20261210B (the whole suite passes in both, runs 182 and 184,
2026-12-27): members are looked up by name when first used. In another version than `H3LibInfo.MadeFor` a mod says so in the log as it loads, and
the error about a missing class, method or field names both versions. `H3LibInfo.Game` is the version of the running game.

## Gotchas

- **Unity members the game never uses don't exist.** The game build strips them, so the wrappers
  don't have them either (`Animator.speed`, for example). A compile error on a well-known Unity
  member usually means that.

- **`load()` may run on a thread il2cpp's GC doesn't know.** Holster's loader calls it on Unity's thread, the Mod Manager's on the process's main
  thread (tid = pid), not Unity's. The game aborts if its garbage collector starts on a thread it doesn't
  know, so H3Lib introduces this one while your code runs. Finding classes and installing hooks is fine;
  for heavy work (or creating game objects), hook something Unity calls, such as an `Update`, and do
  it there the first time (see `csharp/h3dump`).

- **`Hook.Install` hooks are `[UnmanagedCallersOnly]` static methods.** Their parameters are the compiled
  method's: `self` (instance methods), the parameters (objects as `nint`, value types as
  themselves), then the `MethodInfo*` as a last `nint`. An exception escaping one kills the game:
  wrap the body in `try`/`catch` and make sure the original still runs exactly once.
  Structs go by value as themselves, `static Vector3 PointHook(nint self, Vector3 p, nint method)`; use
  `byte` for `bool`. A struct's own methods get a pointer to it as `self`.
  [StructHooks.cs](../apptest/src/StructHooks.cs) has one of each kind.
- **Pointer-swap hooks don't see direct calls.** Unity messages (`Start`, `Update`), virtual calls
  and `runtime_invoke` are caught, whenever the hook is installed. A subclass that overrides a virtual
  method needs its own hook. A non-virtual call compiled into the game jumps
  straight to the original.
- **Game objects are not C# objects.** The game's GC doesn't see an `nint` or a wrapper you keep.
  Keep pointers only as long as the game does, or hold a `GcHandle`. That goes for `IsAlive()` too: nothing of H3Lib runs
  while a scene loads, and by the first frame after it the memory can be something else's.
- **Reference vs value types** in `field_set_value` and `runtime_invoke`: an object is passed as its
  pointer, a value type as a pointer to the value. `GetObject`/`SetObject` vs `Get<T>`/`Set<T>` and
  `Arg.Of(&v)` keep that straight (passing `&obj` crashed MODR 0.1.1-0.1.8).
- **Find methods by exact il2cpp type names**, and pick the non-generic overload
  (`Instantiate(UnityEngine.Object)`, not `Instantiate<T>`). Generic methods are skipped.
- **Venture's libc** lacks some bionic functions. The .NET runtime needs `__sched_cpualloc` and
  friends at start-up; `native/venture_shim.c` provides them inside each `.so`. If the log shows
  `[hle] unimplemented libc.so!<name>`, add that function to the shim.
- **Several C# mods in one game** each run their own runtime and GC. They are linked with
  `-Bsymbolic` so each binds to its own copy of the runtime's exported symbols.
- **Cross-OS NativeAOT** (Windows to Android) isn't supported by .NET; `H3Lib.targets` makes it work
  with `DisableUnsupportedError`, the `linux-bionic-arm64` NativeAOT pack paths and the NDK's clang.
  `bool` is one byte in calls (`DisableRuntimeMarshalling`), as in C++.

## Not yet

Wrappers for generic types and generic structs, pointer parameters, inline hooks, a shared runtime for all C# mods.
