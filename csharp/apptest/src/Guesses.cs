using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using H3Game.Footlong.Serialization;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// What the guide only guessed: doors, status effects, copying things, the autosave, settings and signs. The new
// kinds of events and optional values are tried on the way. The test script puts the player's save back.
static class Guesses
{
    static readonly List<EventTracker_EventType> tracked = [], counted = [];

    public static void Listen() =>
        Hook.After(PlayStatsManager.Methods.OnEventTracked, (PlayStatsManager m, EventTracker_EventType what) => counted.Add(what));

    public static void Run(Action<string, bool> check)
    {
        Part("settings", () => Settings_(check));
        Part("events", () => Events(check));
        Part("copying", () => Copy(check));
        Part("doors", () => Doors(check));
        Part("signs", () => Signs(check));
        GameLoop.After(3, () => Part("effects", () => Effects(check)));
        GameLoop.After(3, () => Part("the autosave", () => Autosave(check)));   // once the guns are gone

        void Part(string name, Action run)
        {
            try
            {
                run();
            }
            catch (Exception e)
            {
                Log.Error($"guesses, {name}", e);
                check($"guesses, {name}: {e.Message}", false);
            }
        }
    }

    static void Settings_(Action<string, bool> check)
    {
        var all = Settings.I!.settings!;
        Log.Info($"{all.Count} settings: {string.Join(", ", all.Select(s => $"{s.Key} {s.Value?.settingType}{(s.Value?.isHidden == true ? " hidden" : "")}{(s.Value?.isDeveloperOnly == true ? " dev" : "")}"))}");
        // They take what was saved, as an object: a boxed number, or something else, which gives none.
        nint five = Il2CppClass.Find("System", "Int32").New();
        unsafe { *(int*)Il2Cpp.Unbox(five) = 5; }
        int? number = Settings.I.GetIntValue(five), none = Settings.I.GetIntValue(0);
        float? real = Settings.I.GetFloatValue(five);
        Log.Info($"an optional number from the game: 5 gives {number?.ToString() ?? "none"}, nothing gives {none?.ToString() ?? "none"}; as a float {real?.ToString() ?? "none"}");
        check("optional results", number == 5 && none == null);
    }

    static void Events(Action<string, bool> check)
    {
        tracked.Clear();
        counted.Clear();
        GameListener listener = EventTracker.I!.ListenOnEventTracked((what, source, more) =>
            tracked.Add(what));
        UnityEngine.GameObject gun = GameItems.SpawnInFront(GameItems.Find("AK74")!)!;
        GcHandle.KeepForever(gun);
        Player.I!.RightInteractionHand!.ForceGrab(gun.GetComponentInChildren<Interactable>(), null, InteractionHand_GrabInput.Grip);
        GameLoop.After(1, () =>
        {
            listener.Stop();
            Log.Info($"the player's actions: heard {string.Join(", ", tracked)}; the stats got {string.Join(", ", counted)}");
            check($"a UnityEvent with three parameters: {tracked.Count}, the hook {counted.Count}", tracked.Count > 0 && counted.Count > 0);
            UnityEngine.Object.Destroy(gun);
        });
    }

    static void Copy(Action<string, bool> check)
    {
        UnityEngine.GameObject made = GameItems.SpawnInFront(GameItems.Find("AK74")!, 1)!;
        FirearmBase gun = made.GetComponentInChildren<FirearmBase>()!;
        GameGuns.AddMagazine(gun);
        GameGuns.FillUp(gun);
        int rounds = GameGuns.Rounds(gun);
        CompoundObjectState state = ObjectSerialization.SaveObjectState(made, false)!;
        GcHandle.KeepForever(state);
        UnityEngine.Object.Destroy(made);
        GameLoop.After(0.3f, () =>
        {
            Vector3 at = Player.I!.Head!.position + Vector3.up;
            UnityEngine.GameObject?[] copies = ObjectSerialization.RestoreObjects(state, at, Quaternion.identity)!.ToArray();
            FirearmBase? copy = copies.Select(c => c!.GetComponentInChildren<FirearmBase>()).FirstOrDefault(c => c != null);
            check($"a copy of a gun: {string.Join(", ", copies.Select(c => c!.name))}; {(copy == null ? 0 : GameGuns.Rounds(copy))} of {rounds} rounds", copy != null && GameGuns.Rounds(copy) == rounds);
            foreach (UnityEngine.GameObject? c in copies) UnityEngine.Object.Destroy(c);
        });
    }

    static void Autosave(Action<string, bool> check)
    {
        AutoStoreLooseItems[] all = GameObjects.All<AutoStoreLooseItems>();
        Log.Info($"autosavers {all.Length}, stored already {string.Join(", ", all.Select(a => a.hasStored))}");
        Log.Info($"the hub items' file before: {HubFile()}");
        if (all.Length == 0) return;
        AutoStoreLooseItems saver = all[0];
        GcHandle.KeepForever(saver);
        int Count() => saver.SerializeLooseItems()?.Count ?? 0;
        int before = Count(), without = 0;
        ItemDef knife = GameItems.Find("PocketKnife")!;
        UnityEngine.GameObject marked = GameItems.SpawnInFront(knife, 1.5f)!, loose = null!;
        GcHandle.KeepForever(marked);
        GameItems.KeepOutOfStorage(marked);
        GameLoop.After(0.5f, () =>
        {
            without = Count();
            loose = GameItems.SpawnInFront(knife, 1)!;
            GcHandle.KeepForever(loose);
        });
        GameLoop.After(1, () =>
        {
            int with = Count();
            check($"loose things the game would save: {before} before, {without} with one kept out, {with} with a loose one too", without == before && with == before + 1);
            saver.Autosave();
        });
        GameLoop.After(2.5f, () =>
        {
            Log.Info($"the hub items' file after an autosave: {HubFile()}");
            saver.StoreLooseItems();   // what leaving the hub should do
        });
        GameLoop.After(4, () =>
        {
            Log.Info($"after storing: the loose one is there {loose.IsAlive()}, the one kept out {marked.IsAlive()}, stored {saver.hasStored}; file {HubFile()}");
            if (loose.IsAlive()) UnityEngine.Object.Destroy(loose);
            if (marked.IsAlive()) UnityEngine.Object.Destroy(marked);
        });
    }

    static string HubFile()
    {
        try
        {
            string path = Path.Combine(UnityEngine.Application.persistentDataPath!, "SaveData/Profile0/footlong.base/HubItemsAutosave.json.gz");
            using var read = new StreamReader(new GZipStream(File.OpenRead(path), CompressionMode.Decompress));
            string text = read.ReadToEnd();
            return text.Length < 200 ? text : $"{text.Length} characters, {text.Split("\"ItemDef\"").Length - 1} items";
        }
        catch (Exception e)
        {
            return e.Message;
        }
    }

    static void Doors(Action<string, bool> check)
    {
        Door[] doors = GameObjects.All<Door>();
        foreach (Door d in doors.Take(12))
            Log.Info($"door {d.name}, {d.Class.Name}: open {d.IsOpen}, locked {d.IsLocked}, can lock {d.CanLock}, coin lock {d.coinLock != null}, moves {d.Animating}");
        Door? door = doors.FirstOrDefault(d => d.isActiveAndEnabled && d.IsFullyClosed && !d.IsLocked);
        if (door == null)
        {
            Log.Info($"NOT TESTED: no closed, unlocked door among {doors.Length}");
            return;
        }
        GcHandle.KeepForever(door);
        var heard = new List<bool>();
        int updates = 0;
        door.ListenOnStateChanged(heard.Add);
        HookListener hook = Hook.After(door.Class.Method("OnUpdate"), (Door d) => updates++);
        door.Open();
        GameLoop.After(3, () =>
        {
            check($"{door.name} opened: {door.IsOpen}, heard {string.Join(", ", heard)}", door.IsOpen && heard.Contains(true));
            Log.Info($"a hook on {door.Class.Name}.OnUpdate ran {updates} times");
            hook.Stop();
            door.Close();
            GameLoop.After(3, () =>
            {
                check($"and closed: {door.IsFullyClosed}, heard {string.Join(", ", heard)}", door.IsFullyClosed && heard.Contains(false));
                bool could = door.CanLock;
                door.SetCoinLockCost(3);
                Log.Info($"with a price of 3: can lock {could} -> {door.CanLock}, locked {door.IsLocked}");
                door.Lock();
                door.Open();
                Log.Info($"told to lock and then open: locked {door.IsLocked}, wants to open {door.shouldOpen}, open {door.IsOpen}");
                door.Unlock();
                door.Close();
                door.SetCoinLockCost(null);
                Log.Info($"without: can lock {door.CanLock}, locked {door.IsLocked}");
            });
        });
    }

    static void Signs(Action<string, bool> check)
    {
        LedSign[] signs = GameObjects.All<LedSign>();
        Log.Info($"{signs.Length} signs: {string.Join(" | ", signs.Take(8).Select(s => s.Text))}");
        if (signs.Length == 0) return;
        string? was = signs[0].Text;
        signs[0].Text = "HELLO";
        check($"a sign says {signs[0].Text}", signs[0].Text == "HELLO");
        signs[0].Text = was!;
    }

    static void Effects(Action<string, bool> check)
    {
        StatusEffectCollection effects = Player.I!._statusEffectCollection!;
        var came = new List<string?>();
        var went = new List<string?>();
        GameListener a = effects.ListenAdded(e => came.Add(e?.Class.Name)), b = effects.ListenRemoved(e => went.Add(e?.Class.Name));
        float gravity = Gravity.I!.GetPlayerGravity().y;
        PlayerEffect[] kinds = Enum.GetValues<PlayerEffect>();
        foreach (PlayerEffect e in kinds) GamePlayer.AddEffect(e, 1, 0.5f);
        check($"effects: {string.Join(", ", kinds.Where(GamePlayer.HasEffect))}; came {string.Join(", ", came)}", kinds.All(GamePlayer.HasEffect) && came.Count == kinds.Length);
        float lightest = gravity;
        GameTimer watch = GameLoop.Every(0, () =>
        {
            if (Gravity.I is { } g) lightest = MathF.Max(lightest, g.GetPlayerGravity().y);
        });
        GameLoop.After(4, () =>
        {
            watch.Stop();
            Log.Info($"gravity {gravity:0.0} -> {lightest:0.0} -> {Gravity.I!.GetPlayerGravity().y:0.0}");
            check($"and went by themselves: {string.Join(", ", went)}", went.Count == kinds.Length && !kinds.Any(GamePlayer.HasEffect));
            check($"low gravity: {gravity:0.0} -> {lightest:0.0}", MathF.Abs(lightest - gravity / 2) < 0.1f);
            a.Stop();
            b.Stop();
        });
    }
}
