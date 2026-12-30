using System;
using System.Collections.Generic;
using System.Linq;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using H3Game.Footlong.FirearmModules;
using H3Game.UnityEngine;
using H3Lib.Unity;
using GameMode = H3Game.Footlong.FirearmModules.FireControlGroup_SelectorPositionType;

namespace H3Lib;

// Fire is for guns without a choice, such as bolt actions.
public enum FireMode { Safe, Fire, SemiAuto, FullAuto, Burst }

// The game's guns.
//
//   GameGuns.WhenFired((gun, held) => ...);      // from anywhere, OnLoad included; so are the other When...
//   GameGuns.WhenAppears(gun => ...);   GameGuns.WhenMagazineIn((gun, magazine) => ...);
//   FirearmBase? gun = GameGuns.Held(ControllerHand.Right);   GameGuns.Of(thing);
//   GameGuns.FillUp(gun);   GameGuns.SetInfiniteAmmo(gun, true);
//   GameGuns.SetFireRate(gun, 2);   GameGuns.SetRecoil(gun, 0.5f);   GameGuns.Restore(gun);
//
// The rest is for Unity's thread only. Changes are for that one gun and are gone when it is.
public static unsafe class GameGuns
{
    // The gun in that hand, also when the hand is on a part of it, such as a grip.
    public static FirearmBase? Held(ControllerHand hand) =>
        Player.I?.GetInteractionHand((Input_XRHand)hand)?.HoldingInteractable is { } thing ? Of(thing.gameObject!) : null;

    // The gun that a thing is, or is a part of. Null for anything else. A gun with something on it, such as a magazine, can
    // hang below a joined object that holds both, and a hand then holds that one: it counts as the gun too.
    public static FirearmBase? Of(GameObject thing) =>
        thing.GetComponentInParent<FirearmBase>(true)
        ?? thing.GetComponentInParent<Interactable>(true)?.Root?.GetComponentInParent<FirearmBase>(true)
        ?? thing.GetComponentInParent<CompoundRigidbody>(true)?.GetComponentInChildren<FirearmBase>(true);

    // --- shots ---------------------------------------------------------------------------------------

    // The game calls its Fire directly, where a hook can't see it, but each gun notes the frame of its last
    // shot. So several shots of one gun in one frame, such as both barrels, count as one.

    static readonly object adding = new();
    static volatile Action<FirearmBase, bool>[] fired = [];
    static bool watching;

    static readonly Dictionary<nint, int> lastShot = [];
    static GcHandle? guns;   // the game's array of the guns in the scene, which keeps them readable
    static int searched = int.MaxValue, nextSearch;

    // For each shot of any gun, with whether the player holds it. At most a frame after the shot; for a gun
    // that has only just appeared, at most 40.
    public static void WhenFired(Action<FirearmBase, bool> action)
    {
        lock (adding) fired = [.. fired, action];
        Watch();
    }

    static void Watch()
    {
        lock (adding)
        {
            if (watching) return;
            watching = true;
        }
        GameLoop.EveryFrame(Look);
    }

    static void Look()
    {
        int frame = Time.frameCount;
        if (frame >= nextSearch) Search(frame);
        nint all = guns!.Target;
        for (int i = 0; i < Il2Cpp.ArrayLength(all); i++)
        {
            var gun = new FirearmBase(Il2Cpp.ArrayData<nint>(all)[i]);
            int last = gun.lastFireAudioFrame;
            if (last == lastShot[gun]) continue;
            lastShot[gun] = last;
            if (H3Game.UnityEngine.Object.IsNativeObjectAlive(gun)) Shot(gun);
        }
    }

    static void Search(int frame)
    {
        nint found = H3Game.UnityEngine.Object.FindObjectsByType(FirearmBase.GameClass.TypeObject, FindObjectsSortMode.None);
        var fresh = new GcHandle(found);
        guns?.Dispose();
        guns = fresh;
        var there = new HashSet<nint>(new Span<nint>(Il2Cpp.ArrayData<nint>(found), (int)Il2Cpp.ArrayLength(found)).ToArray());
        foreach (nint gone in lastShot.Keys.Where(g => !there.Contains(g)).ToArray()) lastShot.Remove(gone);
        foreach (nint gun in there)
        {
            // One that has fired since the last search gets a number that differs, so that Look tells about it.
            int last = new FirearmBase(gun).lastFireAudioFrame;
            lastShot.TryAdd(gun, last > searched ? last - 1 : last);
        }
        searched = frame;
        nextSearch = frame + 40;
        if (appears.Length > 0 || magazineIn.Length > 0 || magazineOut.Length > 0) Meet(there);
    }

    static void Shot(FirearmBase gun)
    {
        bool held = false;
        try
        {
            // The game's own IsHeld can say no while the gun is in a hand.
            held = gun.IsHeld() || Held(ControllerHand.Right)?.Ptr == gun.Ptr || Held(ControllerHand.Left)?.Ptr == gun.Ptr;
            if (Known(gun) is { Infinite: true }) Refill(gun);
        }
        catch (Exception e)
        {
            Log.Error("after a shot", e);
        }
        foreach (Action<FirearmBase, bool> action in fired)
        {
            try
            {
                action(gun, held);
            }
            catch (Exception e)
            {
                Log.Error("when a gun fired", e);
            }
        }
    }

    // --- guns that appear, and their magazines -------------------------------------------------------

    static volatile Action<FirearmBase>[] appears = [];
    static volatile Action<FirearmBase, Magazine>[] magazineIn = [], magazineOut = [];

    // The ones we have met, and which functions know them. Weak: an address can be used again later.
    sealed class Met(nint gun)
    {
        public readonly GcHandle Gun = GcHandle.Weak(gun);
        public readonly HashSet<Action<FirearmBase>> Told = [];
        public List<GameListener>? Wells;
    }

    static readonly List<Met> met = [];

    // For each new gun: spawned, or in the scene when it loads. Also for those that are there already. Up to 40 frames
    // late. One in a closed locker or the like is switched off, and counts from when it is first switched on.
    public static GameListener WhenAppears(Action<FirearmBase> action)
    {
        lock (adding) appears = [.. appears, action];
        nextSearch = 0;
        Watch();
        return new GameListener { Undo = () => { lock (adding) appears = GameLoop.Without(appears, action); } };
    }

    // A magazine clicked into place in a gun, by hand or by code. Not for the one a new gun comes with, nor in the
    // first 40 frames of a gun, nor for rounds put in a gun one by one.
    public static GameListener WhenMagazineIn(Action<FirearmBase, Magazine> action)
    {
        lock (adding) magazineIn = [.. magazineIn, action];
        nextSearch = 0;
        Watch();
        return new GameListener { Undo = () => { lock (adding) magazineIn = GameLoop.Without(magazineIn, action); } };
    }

    // It is out of the gun.
    public static GameListener WhenMagazineOut(Action<FirearmBase, Magazine> action)
    {
        lock (adding) magazineOut = [.. magazineOut, action];
        nextSearch = 0;
        Watch();
        return new GameListener { Undo = () => { lock (adding) magazineOut = GameLoop.Without(magazineOut, action); } };
    }

    static void Meet(HashSet<nint> there)
    {
        foreach (Met gone in met)
        {
            if (gone.Gun.Target != 0) continue;
            foreach (GameListener listener in gone.Wells ?? []) listener.Stop();
            gone.Gun.Dispose();
        }
        met.RemoveAll(m => m.Gun.Target == 0);
        Dictionary<nint, Met> known = met.ToDictionary(m => m.Gun.Target);
        foreach (nint ptr in there)
        {
            if (!known.TryGetValue(ptr, out Met? one)) met.Add(one = new Met(ptr));
            var gun = new FirearmBase(ptr);
            if (one.Wells == null && (magazineIn.Length > 0 || magazineOut.Length > 0)) ListenToWells(gun, one.Wells = []);
            foreach (Action<FirearmBase> action in appears)
                if (one.Told.Add(action)) Try("when a gun appeared", () => action(gun));
        }
    }

    static void ListenToWells(FirearmBase gun, List<GameListener> listeners)
    {
        nint ptr = gun.Ptr;
        Try("listening to a gun's magazine", () =>
        {
            foreach (MagazineWell well in Real(gun.GetMagazineWells()))
            {
                nint last = 0;   // the game now and then says twice that the same one came out
                listeners.Add(well.ListenOnMagazineLock(m =>
                {
                    last = 0;
                    Tell("when a magazine went in", magazineIn, m);
                }));
                listeners.Add(well.ListenOnMagazineRemove(m =>
                {
                    if (m == null || m.Ptr == last) return;
                    last = m.Ptr;
                    Tell("when a magazine came out", magazineOut, m);
                }));
            }
        });

        // The well is the gun's own part, so the gun is alive when this runs.
        void Tell(string where, Action<FirearmBase, Magazine>[] actions, Magazine? magazine)
        {
            if (magazine == null) return;
            foreach (Action<FirearmBase, Magazine> action in actions) Try(where, () => action(new FirearmBase(ptr), magazine));
        }
    }

    static void Try(string where, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Log.Error(where, e);
        }
    }

    // --- rounds --------------------------------------------------------------------------------------

    static T[] Real<T>(IEnumerable<T?>? things) where T : Il2CppObject => things?.Where(t => t != null).Select(t => t!).ToArray() ?? [];

    static Chamber[] Chambers(FirearmBase gun) => gun.GetComponent<Revolver>() is { } revolver
        ? Real(revolver.cylinder?.chambers)
        : Real(Real(gun.GetBarrels()).Select(b => b.chamber));

    // The ones in the gun now, fixed ones included.
    static Magazine[] Magazines(FirearmBase gun) => Real(
        Real(gun.GetMagazineWells()).Select(w => w.CurrentMagazine).Concat(Real(gun.GetInternalMagazines()).Select(m => m.magazine)));

    static bool UsesMagazines(FirearmBase gun) => gun.GetMagazineWells() is { Length: > 0 } || gun.GetInternalMagazines() is { Length: > 0 };

    // Whether a round that can be fired is in the chamber (for a revolver, in any).
    public static bool IsLoaded(FirearmBase gun) => Chambers(gun).Any(c => c.LoadedRound() is { fired: false });

    // How many it can still fire: in the magazine and the chamber. While the bolt moves, the round that is
    // on its way between them isn't counted.
    public static int Rounds(FirearmBase gun) =>
        Chambers(gun).Count(c => c.LoadedRound() is { fired: false }) + Magazines(gun).Sum(m => m.RoundCount());

    // What it fires next: the round in the chamber, or else in the magazine. Null when it is empty.
    // GameItems.NameOf gives its name.
    public static ItemDef? Round(FirearmBase gun) =>
        Chambers(gun).Select(c => c.LoadedRound()).FirstOrDefault(r => r is { fired: false })?.def
        ?? Magazines(gun).Select(First).FirstOrDefault(r => r != null);

    static ItemDef? First(Magazine magazine) => magazine.RoundCount() > 0 ? magazine.RoundHolder?.GetRound(0)?.def : null;

    // Fills the magazine and the chamber, and gives how many rounds that took. round: which kind, else the
    // kind that is in the gun or that the game gives it. Rounds that don't fit the gun aren't loaded, and
    // those already in it stay. The chamber is left alone while the action is open. It doesn't cock the gun:
    // gun.SetHammerCocked(true) does.
    public static int FillUp(FirearmBase gun, ItemDef? round = null)
    {
        int added = FillMagazines(gun, round);
        // One that fires from an open bolt has nothing in the chamber until then.
        bool feeds = UsesMagazines(gun);
        if (feeds && (gun.IsActionOpen() || gun.GetComponent<SelfLoadingFirearm>()?.fireControlGroup?.HasOpenBoltSear == true)) return added;
        round ??= Usual(gun);
        if (round == null) return added;
        foreach (Chamber chamber in Chambers(gun))
        {
            RoundData? now = chamber.LoadedRound();
            if (now is { fired: false }) continue;
            RoundData made = NewRound(round);
            if (!RoundHolder.IsRoundCompatible(made, chamber.compatibleRoundTypes)) continue;
            while (chamber.roundHolder!.RoundCount() > 0) chamber.roundHolder.RemoveRound(0);
            chamber.LoadRound(made, true);
            added++;
        }
        return added;
    }

    // Fills one that isn't in a gun, or is: with this kind, else the kind in it or its usual one.
    public static int FillUp(Magazine magazine, ItemDef? round = null)
    {
        ItemDef? kind = round ?? First(magazine);
        if (kind == null && GameItems.Of(magazine.gameObject!)?.GetProperty<ItemRoundContainerDef>() is { } def && !def._defaultRound.IsEmpty) kind = def._defaultRound.Asset;
        return kind == null ? 0 : Fill(magazine, kind);
    }

    // Pulls the bolt all the way back, as a player does with the handle, and its spring closes it in the next
    // moments: that throws out what is in the chamber, takes a round from the magazine and cocks the gun. False for
    // guns without such a bolt.
    public static bool Rack(FirearmBase gun)
    {
        if (gun.GetCyclicBolt(0) is not { } bolt) return false;
        for (int i = 1; i <= 20; i++) bolt.MoveBoltTo(i / 20f, 0.01f);
        return true;
    }

    static int FillMagazines(FirearmBase gun, ItemDef? round)
    {
        int added = 0;
        foreach (Magazine magazine in Magazines(gun))
        {
            ItemDef? kind = round ?? First(magazine) ?? Usual(gun);
            if (kind != null) added += Fill(magazine, kind);
        }
        return added;
    }

    static int Fill(Magazine magazine, ItemDef kind)
    {
        int added = 0;
        for (; added < 1000; added++)
        {
            RoundData made = NewRound(kind);
            if (!magazine.CanLoadRound(made)) break;
            // At the far end: the bolt may just be taking the first one.
            magazine.RoundHolder!.LoadRound(made, magazine.RoundCount());
        }
        return added;
    }

    // The kind in the gun, spent ones too, or else what the game gives it.
    static ItemDef? Usual(FirearmBase gun) =>
        Round(gun) ?? Chambers(gun).Select(c => c.LoadedRound()?.def).FirstOrDefault(d => d != null)
        ?? GameItems.Of(gun.gameObject!)?.GetProperty<ItemFirearmDef>()?.DefaultRounds?.FirstOrDefault(d => d != null);

    static RoundData NewRound(ItemDef item)
    {
        var made = new RoundData(RoundData.GameClass.New());
        RoundData.GameClass.Method(".ctor", "Footlong.Content.ItemDef").Invoke(made, item);
        return made;
    }

    // Puts an empty magazine that fits into a gun that has none. Null if the game has no such magazine or it
    // can't go in. FillUp fills it.
    public static Magazine? AddMagazine(FirearmBase gun)
    {
        MagazineWell? well = Real(gun.GetMagazineWells()).FirstOrDefault(w => w.CurrentMagazine == null);
        if (well == null) return null;
        HashSet<string?> fits = [.. well._compatibleContainerTypes?.Select(t => t.RefId) ?? []];
        float usual = GameItems.Of(gun.gameObject!)?.GetProperty<ItemFirearmDef>()?.Capacity ?? 0;
        ItemDef? item = GameItems.With<ItemRoundContainerDef>()
            .Select(i => (Item: i, Def: i.GetProperty<ItemRoundContainerDef>()!))
            .Where(m => !m.Def._type.IsEmpty && fits.Contains(m.Def._type.RefId))
            .OrderBy(m => MathF.Abs(m.Def.Capacity - usual)).FirstOrDefault().Item;
        return item == null ? null : AddMagazine(gun, item);
    }

    // This one. Null if there is no empty place for a magazine or it doesn't fit.
    public static Magazine? AddMagazine(FirearmBase gun, ItemDef item)
    {
        MagazineWell? well = Real(gun.GetMagazineWells()).FirstOrDefault(w => w.CurrentMagazine == null);
        if (well == null) return null;
        GameObject? made = GameItems.Spawn(item, well.transform!.position, well.transform.rotation);
        Magazine? magazine = made?.GetComponentInChildren<Magazine>();
        if (magazine != null && well.TryInsertMagazine(magazine, 1, true))
        {
            if (!well.HasLockedMagazine) well.LockMagazine(true);
            return magazine;
        }
        if (made != null) H3Game.UnityEngine.Object.Destroy(made);
        return null;
    }

    // --- changes -------------------------------------------------------------------------------------

    // What a gun was like before we changed it; null for what we didn't.
    sealed class Change
    {
        public required GcHandle Gun;   // weak: an address can be used again later
        public float? FireRate, Recoil;
        public float[]? BoltMass, Spring, Gas;   // one for each bolt or barrel
        public FireMode? Mode;
        public bool Infinite;
    }

    static readonly List<Change> changes = [];

    static Change? Known(FirearmBase gun) => changes.Find(c => c.Gun.Target == gun.Ptr);

    static Change ChangeOf(FirearmBase gun)
    {
        foreach (Change c in changes)
            if (c.Gun.Target == 0) c.Gun.Dispose();
        changes.RemoveAll(c => c.Gun.Target == 0);
        Change? known = Known(gun);
        if (known == null) changes.Add(known = new Change { Gun = GcHandle.Weak(gun) });
        return known;
    }

    // Fills it now and after every shot, so the magazine never runs out. The gun still works as always: a
    // bolt has to be worked, and a gun that takes magazines needs one in it. In guns without a magazine, such
    // as revolvers, the spent case becomes a new round.
    public static void SetInfiniteAmmo(FirearmBase gun, bool on)
    {
        Change change = ChangeOf(gun);
        if (on == change.Infinite) return;
        change.Infinite = on;
        if (!on) return;
        FillUp(gun);
        nextSearch = 0;
        Watch();
    }

    public static bool HasInfiniteAmmo(FirearmBase gun) => Known(gun) is { Infinite: true };

    static void Refill(FirearmBase gun)
    {
        if (UsesMagazines(gun))
        {
            FillMagazines(gun, null);
            return;
        }
        foreach (Chamber chamber in Chambers(gun))
        {
            if (chamber.LoadedRound() is not { fired: true } spent) continue;
            spent.fired = false;
            chamber.OnContentsChanged();   // shows it and weighs it again
        }
    }

    // How fast the gun's own mechanism runs: 2 is twice as fast as it was, 1 as it was. False for guns that
    // are worked by hand.
    public static bool SetFireRate(FirearmBase gun, float times)
    {
        if (gun.GetComponent<SelfLoadingFirearm>() is not { } self) return false;
        self.timescale = (ChangeOf(gun).FireRate ??= self.timescale) * times;
        return true;
    }

    // How hard it kicks: 0 not at all, 1 as it was.
    public static bool SetRecoil(FirearmBase gun, float times)
    {
        if (gun.recoil is not { } recoil) return false;
        recoil.recoilFactor = (ChangeOf(gun).Recoil ??= recoil.recoilFactor) * times;
        return true;
    }

    // The parts that work the gun, all compared to its own. A light bolt cycles faster and a heavy one slower; a stiff
    // spring closes faster. Without gas the bolt stays shut. False for guns that don't have the part.
    public static bool SetBoltMass(FirearmBase gun, float times) =>
        Bolts(gun) is { Length: > 0 } bolts && Scale(bolts, ref ChangeOf(gun).BoltMass, b => b.mass, (b, v) => b.mass = v, times);

    public static bool SetSpring(FirearmBase gun, float times) =>
        Springs(gun) is { Length: > 0 } springs && Scale(springs, ref ChangeOf(gun).Spring, s => s.springConstant, (s, v) => s.springConstant = v, times);

    public static bool SetGas(FirearmBase gun, float times) =>
        GasBarrels(gun) is { Length: > 0 } barrels && Scale(barrels, ref ChangeOf(gun).Gas, b => b.gasPortFactor, (b, v) => b.gasPortFactor = v, times);

    // Whether it has a bolt that works by itself.
    public static bool HasBolt(FirearmBase gun) => Bolts(gun).Length > 0;

    static CyclicBolt[] Bolts(FirearmBase gun) => Real(gun.GetComponent<SelfLoadingFirearm>()?.GetCyclicBolts());
    static CyclicBolt_Spring[] Springs(FirearmBase gun) => Real(Bolts(gun).Select(b => b.mainSpring));
    static Barrel[] GasBarrels(FirearmBase gun) => Bolts(gun).Any(b => b.UsesGas) ? [.. Real(gun.GetBarrels()).Where(b => b.hasGasPort)] : [];

    static bool Scale<T>(T[] things, ref float[]? own, Func<T, float> get, Action<T, float> set, float times)
    {
        own ??= [.. things.Select(get)];
        for (int i = 0; i < System.Math.Min(own.Length, things.Length); i++) set(things[i], own[i] * times);
        return true;
    }

    // Compared to how it was: 1 if nothing was changed.
    public static float FireRate(FirearmBase gun) => Times(gun.GetComponent<SelfLoadingFirearm>()?.timescale, Known(gun)?.FireRate);
    public static float Recoil(FirearmBase gun) => Times(gun.recoil?.recoilFactor, Known(gun)?.Recoil);

    public static float BoltMass(FirearmBase gun) => Known(gun)?.BoltMass is { } own ? Times(Bolts(gun).FirstOrDefault()?.mass, own[0]) : 1;
    public static float Spring(FirearmBase gun) => Known(gun)?.Spring is { } own ? Times(Springs(gun).FirstOrDefault()?.springConstant, own[0]) : 1;
    public static float Gas(FirearmBase gun) => Known(gun)?.Gas is { } own ? Times(GasBarrels(gun).FirstOrDefault()?.gasPortFactor, own[0]) : 1;

    static float Times(float? now, float? before) => now is { } n && before is { } b && b != 0 ? n / b : 1;

    // The positions of its selector: Safe, SemiAuto, Burst, FullAuto. Without one, only the mode it always has.
    public static List<FireMode> Modes(FirearmBase gun)
    {
        List<FireMode> modes = [.. Real(gun.GetComponent<SelfLoadingFirearm>()?.fireControlGroup?.selectors?.selectors)
            .SelectMany(s => Real(s.selectorPositions)).Select(p => (FireMode)p.type).Distinct()];
        return modes.Count > 0 ? modes : [Mode(gun)];
    }

    public static FireMode Mode(FirearmBase gun) => (FireMode)gun.GetFiringMode();

    // As the player does with the selector, so only to one of Modes; false for others.
    public static bool SetMode(FirearmBase gun, FireMode mode)
    {
        if (!Modes(gun).Contains(mode)) return false;
        FireMode now = Mode(gun);
        if (now == mode) return true;
        ChangeOf(gun).Mode ??= now;
        gun.SetFiringMode((GameMode)mode);
        return true;
    }

    // Undoes all the Set... functions above.
    public static void Restore(FirearmBase gun)
    {
        if (Known(gun) is not { } change) return;
        if (change.FireRate is { } rate) gun.GetComponent<SelfLoadingFirearm>()!.timescale = rate;
        if (change.Recoil is { } kick && gun.recoil is { } recoil) recoil.recoilFactor = kick;
        if (change.BoltMass != null) SetBoltMass(gun, 1);
        if (change.Spring != null) SetSpring(gun, 1);
        if (change.Gas != null) SetGas(gun, 1);
        if (change.Mode is { } mode) gun.SetFiringMode((GameMode)mode);
        change.Gun.Dispose();
        changes.Remove(change);
    }
}
