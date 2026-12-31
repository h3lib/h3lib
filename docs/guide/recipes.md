# Recipes: how do I...

Short pieces of code for H3Lib mods. Unless it says otherwise, a recipe goes into your mod's `OnLoad`:

```csharp
public sealed class MyMod : Mod
{
    protected override void OnLoad()
    {
        // the recipe
    }
}
```

These lines at the top of the file are enough for all of them:

```csharp usings
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using H3Game;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using H3Game.Footlong.Serialization;
using H3Game.UnityEngine;
using H3Lib;
using H3Lib.Unity;
using Object = H3Game.UnityEngine.Object;
```

**Tested** means that the calls in it were seen working in the game, in our own test mod or mods. That was with a
simulated headset, not with real hands. **Untested** means that it compiles and that the game has these functions, but
nobody has run it yet: try it before you build on it.

Three things to know first:

- `OnLoad` runs before the game has started. Do things later: when a button is pressed, when the player appears, or
  every few seconds. The game's own functions work only on Unity's thread; everything in `GameLoop`, `Controls` and the
  `Listen...` functions runs there.
- There is no player while a scene loads, so `Player.I` can be null. The same goes for `Items.I` and the other managers.
- The game saves by itself. Money, experience, flags and what lies in the hub end up in the player's save. Recipes that
  touch it say so. Try things in the sandbox first, and [make a backup](#make-a-backup-of-the-save).

## Items and guns

### Spawn a gun in front of the player

**Tested.** The name can be the game's own or the one players see.

```csharp
Controls.WhenPressed(ControllerHand.Left, ControllerButton.Primary, () =>
{
    if (GameItems.Find("AK74") is { } gun) GameItems.SpawnInFront(gun);
});
```

### List all guns

**Tested.** `ItemFirearmDef` is what makes an item a gun. Other kinds work the same way.

```csharp
GameLoop.WhenPlayerAppears(_ =>
{
    foreach (ItemDef gun in GameItems.With<ItemFirearmDef>())
        Log.Info($"{gun.name} = {GameItems.NameOf(gun)}");
});
```

### See what the player holds

**Tested.**

```csharp
GameLoop.Every(1, () =>
{
    ItemDef? held = GameItems.Held(ControllerHand.Right);
    Log.Info(held == null ? "nothing" : GameItems.NameOf(held));
});
```

### See what the player wears

```csharp
foreach (var (place, item) in GamePlayer.Worn) Log.Info($"{place}: {item.name}");
```

### Use a model of the game

The game keeps its models as references, which wrappers show as `nint`. `Load` gives the object behind one. Copy it, never change it.

```csharp
UnityEngine.GameObject? hat = GameItems.Prefab(item);
UnityEngine.GameObject? rig = GameContent.Load<UnityEngine.GameObject>(item.GetProperty<ItemWearableDef>()!.sosigWornPrefab);
```

Rigs and outfits have a `sosigWornPrefab`. Hats, glasses, belts and backpacks don't: their own prefab holds the `SosigWearable`.

### Do something when the player picks something up

```csharp
GameItems.WhenPickedUp((thing, hand) =>
{
    if (GameItems.Of(thing) is { } item) Log.Info($"{hand} hand: {GameItems.NameOf(item)}");
});
```

`GameItems.WhenDropped` is the same for letting go. Doors and levers count too; for those `GameItems.Of` gives null.

### Do something when a gun is reloaded

```csharp
GameGuns.WhenMagazineIn((gun, magazine) => Log.Info($"{GameGuns.Rounds(gun)} rounds"));
```

`GameGuns.WhenMagazineOut` tells when it is out, and `GameGuns.WhenAppears(gun => ...)` about each new gun. Rounds put in one by
one, as in a revolver, aren't told about.

### Copy what the player holds

**Untested.** This reads the object with everything on it, such as its magazine and rounds, and makes it again. It
doesn't touch the save, but in the hub the copy may be put into the storage.

```csharp
Controls.WhenPressed(ControllerHand.Left, ControllerButton.Secondary, () =>
{
    if (Player.I?.RightInteractionHand?.HoldingInteractable?.gameObject is not { } held) return;
    CompoundObjectState? state = ObjectSerialization.SaveObjectState(held, false);
    Vector3 at = held.transform!.position;
    at.y += 0.3f;
    ObjectSerialization.RestoreObjects(state, at, Quaternion.identity);
});
```

### Clear up empty magazines

**Untested.** What the player carries stays, by the name of the function.

```csharp
GameLoop.Every(60, () =>
{
    if (Items.I != null) Items.ClearUnequippedEmptyRoundContainers();
});
```

## The player

### Know when the player is hurt or dies

**Tested** for being hurt, with an event raised by code and no real damage. Dying is **untested**.

```csharp
GameLoop.WhenPlayerAppears(player =>
{
    player.ListenOnTakeDamage(damage => Log.Info($"hurt for {damage.amount}"));
    player.ListenOnDie(_ => Log.Info("dead"));
});
```

### Heal the player slowly

**Untested.**

```csharp
GameLoop.Every(1, () =>
{
    if (Player.I is { } player && player.CurrentHealth > 0 && player.CurrentHealth < player.MaxHealth)
        player.Heal(player.MaxHealth * 0.02f);
});
```

### Give the player low gravity

**Tested**, except for the change of scene. The function is asked each time, so it can look at a setting. If you listened
twice to the same object, gravity would be halved twice, so this stops the old one first.

```csharp
GameListener? gravity = null;
GameLoop.WhenPlayerAppears(_ =>
{
    gravity?.Stop();
    gravity = Gravity.I?.ListenModifyPlayerGravity(g => g.Value *= 0.5f);
});
```

`ListenModifyPhysicsGravity` is for things, and `ListenModifyAllGravity` for both, by the names.

### Give the player a power-up

**Tested**: all of these start and end, but only low gravity was seen to do its work. The last number is how strong it is;
for low gravity, 0.5 halves it and 1 takes it away. Others: `InfiniteAmmo`, `Ghost`, `QuadDamage`, `Healing`,
`DamageResist`, `MuscleMeat`.

```csharp
Controls.WhenPressed(ControllerHand.Left, ControllerButton.Primary, () =>
    GamePlayer.AddEffect(PlayerEffect.LowGravity, 20, 0.5f));
```

### Use slow motion

**Tested.** Half speed for 4 seconds.

```csharp
Controls.WhenPressed(ControllerHand.Right, ControllerButton.Primary, () => GameWorld.SlowMotion(0.5f, 4));
```

### Fade the view to black and back

**Untested.** That a colour with alpha 0 is "no fade" is a guess. Keep the second part, or the player stays blind.

```csharp
Controls.WhenPressed(ControllerHand.Right, ControllerButton.Secondary, () =>
{
    ViewFade.FadeToColor(new Color(0, 0, 0, 1), 0.5f, true);
    GameLoop.After(1, () => ViewFade.FadeToColor(new Color(0, 0, 0, 0), 0.5f, true));
});
```

## Buttons, messages and sounds

### React to a button, and vibrate

**Tested** with simulated controllers. Nobody has felt the vibration yet.

```csharp
Controls.WhenPressed(ControllerHand.Left, ControllerButton.Primary, () =>
{
    Controls.Buzz(ControllerHand.Left, 0.5f, 0.1f);
    Log.Info("pressed");
});
```

### Show the player a message

**Tested.** Messages wait for each other.

```csharp
GameLoop.WhenPlayerAppears(_ => GameMessage.Show("My mod", "It is <b>on</b>."));
```

### Give my mod a page in the hub

**Tested**, by a simulated hand. It is on the board right of the stairs, and only in mods that share H3Lib (`h3lib.qmod`); in others it does nothing.

```csharp
ModPages.Add("My mod", "Hold a gun and press <b>A</b>.");
ModPages.Add("My numbers", () => $"Guns here: <b>{GameObjects.All<FirearmBase>().Length}</b>");   // asked again while somebody is near
```

### Play my own sound

**Tested** that it plays without errors; nobody has listened to it. The file has to be on the headset; this one is made by the mod.

```csharp
string file = ModData.Combine("Mods/mymod/beep.wav");
GameSound? beep = null;
Controls.WhenPressed(ControllerHand.Left, ControllerButton.Secondary, () =>
{
    if (beep == null)
    {
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        GameSound.WriteTone(file, 1000, 0.2f);
        beep = GameSound.Load(file);
    }
    beep.Play(0.5f);
});
```

A sound that comes with the mod instead: put it in a folder `sounds` next to the code, and it is in the `.qmod`. `GameVolume` makes it follow the player's volume.
This needs H3Lib 0.16.

```csharp
GameSound ding = GameSound.BuiltIn("ding.wav");
ding.Play(0.5f * GameSound.GameVolume);
```

### Replace one of the game's sounds

**Tested** with a click: it is heard as it starts, and silenced its volume is 0. Nobody has listened to it. Needs H3Lib 0.16. `GameSound.GameSounds` lists the names.

```csharp
GameSound beep = GameSound.BuiltIn("beep.wav");
GameSound.WhenGameSoundStarts(s =>
{
    if (s.Name != "event:/Sfx/H3VR/Misc/GenericDial_Click") return;
    s.Silence();
    beep.PlayAt(s.Position);
});
```

### Make an app on the vendo, with a setting that is kept

**Tested.** A control with a key (here `speed`) saves itself in your mod's settings file, not in the player's save.

```csharp file
public sealed class SpeedApp : VendoApp
{
    public SpeedApp() : base("SPEEDR", new Color(0.2f, 0.6f, 0.3f)) { }

    protected override void Build(VendoPage page)
    {
        page.Title("Sosig speed");
        page.Slider("Times", 0.5f, 3, "speed", 1);
        page.Button("Hello", () => Log.Info($"speed is {Settings.GetFloat("speed", 1)}"));
    }
}
```

and in `OnLoad`:

```csharp
VendoApp.Register<SpeedApp>();
```

## Sosigs

### Spawn a Sosig

**Tested.** This one is on the player's side. For an enemy take another `AIManager_Team`.

```csharp
Controls.WhenPressed(ControllerHand.Left, ControllerButton.Primary, () =>
{
    if (Player.I?.Head is not { } head || GameSosigs.Profiles.FirstOrDefault() is not { } profile) return;
    Vector3 at = Player.I.transform!.position;
    at.x += head.forward.x * 2;
    at.z += head.forward.z * 2;
    GameSosigs.Spawn(profile, at, AIManager_Team.Friendly, loot: false);
});
```

`GameSosigs.Find("name")` gives a certain kind.

### Give one Sosig other colours

**Tested** with a SoSec guard: the guard beside it kept its own. `renderer.materials` makes copies for that Sosig only; `sharedMaterials` would
change every guard. Do it a second after it is made, when it has its clothes on.

```csharp
GameSosigs.WhenAppears(sosig => GameLoop.After(1, () =>
{
    if (sosig.profile?.name != "SProfile_SoSecGuard_T1" || !sosig.IsAlive() || sosig.Dead) return;
    foreach (SosigWearable? worn in sosig.body!.wearing!)
        foreach (var r in GameObjects.All<H3Game.UnityEngine.MeshRenderer>(true).Where(r => r.transform!.IsChildOf(worn!.transform)))
            foreach (var m in r.materials!)
                if (m!.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(0.15f, 0.3f, 0.9f));
}));
```

This one does it for every SoSec guard; for a single one, do the same after `GameSosigs.Spawn`. `csharp/apptest/src/Desk.cs` puts one behind a
desk, unarmed, with a box of answers to choose from.

### Make all Sosigs faster

**Tested**: the game's own function for the speed gives the changed number. Nobody has watched them run yet. It should count for all of
them, also those that come later.

```csharp
GameLoop.Run(() => Sosig.ListenModifySpeedGlobal(speed => speed.Value *= 1.5f));   // Run: once the game has started
```

### Make Sosigs better or worse at something

**Tested** in Venture and RETUBED, with Grit. The skills are Alacrity, Brawn, Perception, Reflex, Coordination, Grit and Nerve, from 1 to 10. This needs H3Lib 0.19.0 or newer.

```csharp
GameLoop.Run(() => GameSosigs.SetSkill(GameSosigs.Find("SProfile_SoSecGuard_T1")!, SosigStats.Grit, 10));   // every guard of this kind
```

Give a `Sosig` in place of the kind to change only that one. `Stop()` on what it returns puts it back.

### Turn every enemy weenie to the player's side

**Tested** in Venture and RETUBED, in the hub. Weenies are the small drones. This needs H3Lib 0.19.0 or newer.

```csharp
GameWeenies.WhenAppears(weenie =>
{
    if (weenie.team == AIManager_Team.Hostile) GameWeenies.SetTeam(weenie, AIManager_Team.Friendly);
});
```

A turned one leaves you alone and goes after hostile Sosigs. What it does to them depends on its kind: the bomb, `WeenieBot_Detonator`, hurts them;
the blade, `WeenieBot_Meathack`, flies up to them but did them no harm, just as the game's own hostile ones don't harm friendly Sosigs.

### A weenie that helps the player

**Tested** in Venture and RETUBED, in the hub. In the game itself weenies only help Sosigs. This needs H3Lib 0.19.0 or newer.

```csharp
Weenie w = GameWeenies.Spawn(GameWeenies.Find("WeenieBot_Healer")!, GamePlayer.Position + new Vector3(0, 2, 0), AIManager_Team.Friendly)!;
GameListener help = GameWeenies.HelpPlayer(w);   // help.Stop() ends it
```

What each kind does for the player:

- `WeenieBot_Healer`: 5 health a second.
- `WeenieBot_Shield`: a hit does half the damage.
- `WeenieBot_Ammo`: the guns in their hands stay full.
- `WeenieBot_Juicer_All`: they walk 30% faster and hold guns steadier.

It flies along with the player, and jumps to them if a wall stops it. It helps up to 10 m away.
An enemy weenie works too: `HelpPlayer` turns it first.

### Count dead Sosigs

**Tested**, with a Sosig killed by code. It counts every death, also those the player had nothing to do with.

```csharp
int dead = 0;
GameSosigs.WhenDies(sosig => Log.Info($"{++dead} dead, the last was {sosig.profile?.DisplayName}"));
```

## Scenes and time

### Do something every few seconds, once, or each frame

**Tested.** The timers stand still while the game is paused. An error in one is logged and doesn't stop the others.

```csharp
GameTimer clock = GameLoop.Every(5, () => Log.Info("five more seconds"));
GameLoop.After(60, () => clock.Stop());
GameLoop.EveryFrame(() => { /* keep this short: it runs 72 times a second or more */ });
```

### Do something only in the hub, or only in the sandbox

**Tested**, except for the comparison with `CommonGameModes`.

```csharp
GameLoop.WhenSceneChanges(scene =>
{
    if (scene.Name == "Hub") Log.Info("home");
    if (scene.GameMode == CommonGameModes.Sandbox) Log.Info("free play");
});
```

### Know when the game is paused

**Untested**: listening works, but nobody has paused the game with it yet.

```csharp
GameLoop.Run(() =>
{
    H3Game.Footlong.Pause.ListenGamePaused(() => Log.Info("paused"));
    H3Game.Footlong.Pause.ListenGameUnpaused(() => Log.Info("goes on"));
});
```

### Go to another scene

**Tested** with the hub, the Indoor Range and the Proving Grounds. What the player wears and has on the sling comes along,
also from the hub into the sandbox, which the game itself doesn't allow. Add `keepItems: false` for the place's usual gear
instead; the hub gives the player's own back. Leaving a Facility run like this probably loses it.

```csharp
Controls.WhenPressed(ControllerHand.Left, ControllerButton.Secondary, () =>
    GameWorld.LoadScene(GameWorld.FindScene("Indoor Range")!));
```

### Start a Facility run

**Tested.** One level of free play, which earns nothing. The same seed makes the same rooms. Whether it replaces a saved
campaign run isn't known, so try it on a save without one.

```csharp
Controls.WhenPressed(ControllerHand.Left, ControllerButton.Secondary, () =>
{
    FacilityLevel? offices = GameContent.All<FacilityLevel>().Find(l => l.name == "FLevel_Bunker2_Offices");
    GameWorld.StartFacility(offices, seed: 1234);
});
```

## Progress and settings

### Read the player's money, level and statistics

**Untested.** Reading changes nothing.

```csharp
GameLoop.WhenPlayerAppears(_ =>
{
    if (EconomyManager.I == null || ExperienceManager.I == null) return;
    Log.Info($"money {EconomyManager.CurrentMoney}, level {ExperienceManager.GetCurrentLevel()}");
    if (PlayStatsManager.I?.Stats is { } stats) Log.Info($"{stats.ShotsFired} shots, {stats.Deaths} deaths");
});
```

### Give the player money

**Untested. This changes the player's save.** Do it only when the player asks for it, and never in `OnLoad` or a timer.

```csharp
Controls.WhenPressed(ControllerHand.Right, ControllerButton.Secondary, () =>
{
    if (EconomyManager.I != null) EconomyManager.AddCurrency(new Currencies { Money = 100 });
});
```

### Read one of the game's settings

**Untested.** List them once to find the key you need, then use `GetSetting(key)`. `settingType` says which value counts.

```csharp
GameLoop.WhenPlayerAppears(_ =>
{
    if (Settings.I?.settings is not { } all) return;
    foreach (var (key, setting) in all)
        if (setting != null) Log.Info($"{key}: {setting.name}, {setting.settingType}, {setting.boolValue}, {setting.floatValue}");
});
```

### Follow everything the player does

**Tested.** The game reports kills, shots, grabs, jumps and about 50 more things. Some, such as `UnCrouch`, can come in
every frame, so pick the ones you want.

```csharp
Hook.After(PlayStatsManager.Methods.OnEventTracked, (PlayStatsManager stats, EventTracker_EventType what) =>
{
    if (what == EventTracker_EventType.Grab) Log.Info("picked something up");
});
```

`EventTracker.I!.ListenOnEventTracked((what, source, more) => ...)` does the same once the player is there, and can be stopped.

### Notice doors, and open them

**Tested** in the hub. A locked door stays shut until `door.Unlock()`.

```csharp
GameLoop.WhenPlayerAppears(_ =>
{
    foreach (Door door in GameObjects.All<Door>())
        door.ListenOnStateChanged(open => Log.Info($"{door.name} is {(open ? "open" : "closed")}"));
});
```

### Copy a gun with everything on it

**Tested** with a loaded AK: the magazine and all its rounds came along.

```csharp
Controls.WhenPressed(ControllerHand.Left, ControllerButton.Secondary, () =>
{
    if (GameGuns.Held(ControllerHand.Right)?.gameObject is not { } gun) return;
    CompoundObjectState? copy = ObjectSerialization.SaveObjectState(gun, false);
    ObjectSerialization.RestoreObjects(copy, gun.transform!.position + Vector3.up * 0.5f, Quaternion.identity);
});
```

### Protect Sosigs from damage

**Tested.** This is asked for each hit on any Sosig. Stop the listener to end it.

```csharp
GameListener shield = Sosig.ListenModifyDamageResistGlobal(hit =>
{
    hit.Value.summary.amount = 0;
    hit.Value.ignored = true;
});
```

### Bring a dead Sosig back

**Tested** on one with a broken neck. It gets up within 2 seconds.

```csharp
GameSosigs.WhenDies(sosig =>
{
    GcHandle keep = new(sosig);   // or the game may use its memory for something else before the 3 seconds are over
    GameLoop.After(3, () =>
    {
        if (sosig.IsAlive()) sosig.body?.Revive();
        keep.Dispose();
    });
});
```

### Keep a spawned thing out of the player's storage

**Tested**: the game then leaves it out when it saves the loose things of the hub.

```csharp
Controls.WhenPressed(ControllerHand.Left, ControllerButton.Primary, () =>
{
    if (GameItems.SpawnInFront(GameItems.Find("AK74")!) is { } gun) GameItems.KeepOutOfStorage(gun);
});
```

### Make a backup of the save

**Untested.** Copies the files of the current slot next to your mod's data, once per game start.

```csharp
bool done = false;
GameLoop.WhenPlayerAppears(_ =>
{
    if (done || SaveManager.CurrentProfileIndex < 0) return;
    done = true;
    string? from = SaveManager.GetProfileFolder(SaveManager.CurrentProfileIndex);
    if (from == null || !System.IO.Directory.Exists(from)) return;
    string to = ModData.Combine($"Mods/mymod/backup/{DateTime.Now:yyyyMMdd-HHmmss}");
    System.IO.Directory.CreateDirectory(to);
    foreach (string file in System.IO.Directory.GetFiles(from))
        System.IO.File.Copy(file, System.IO.Path.Combine(to, System.IO.Path.GetFileName(file)));
    Log.Info($"save copied to {to}");
});
```

## Fun

### Shoot confetti

**Untested.** Both are timers of the game: guns shoot confetti and Sosigs burst into it until they run out.

```csharp
Controls.WhenPressed(ControllerHand.Left, ControllerButton.Primary, () =>
{
    if (MuzzleFlashManager.I is { } muzzle)
    {
        BoolTimer t = muzzle.muzzleConfetti;
        t.Set(60);
        muzzle.muzzleConfetti = t;
    }
    if (GoreManager.I is { } gore)
    {
        BoolTimer t = gore.enableConfettiGore;
        t.Set(60);
        gore.enableConfettiGore = t;
    }
});
```

### Light up a place for a moment

**Untested.** The numbers are brightness, reach in metres and seconds.

```csharp
Controls.WhenPressed(ControllerHand.Left, ControllerButton.Secondary, () =>
{
    if (Player.I?.Head is { } head)
        MuzzleFlashManager.I?.CreateLightFlash(head.position, new Color(1, 0.8f, 0.4f), 5, 6, 0.3f);
});
```
