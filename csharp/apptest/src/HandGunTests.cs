using System;
using System.Collections.Generic;
using System.Linq;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using H3Game.Footlong.FirearmModules;
using H3Lib;
using H3Lib.Unity;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// The guide's guesses about guns worked by hand: bolt-action, break-action and the revolver's cylinder.
static class HandGunTests
{
    static Action<string, bool> check = null!;
    static readonly List<UnityEngine.GameObject> spawned = [];

    public static void Run(Action<string, bool> c)
    {
        check = c;
        GameTask.Run(Tests);
    }

    static async GameTask Tests()
    {
        try
        {
            await Part("which guns", Which);
            await Part("bolt action", Bolt);
            await Part("break action", Break);
            await Part("cylinder", Cylinder);
        }
        finally
        {
            for (int i = spawned.Count - 1; i >= 0; i--)
                if (spawned[i] != null) UnityEngine.Object.Destroy(spawned[i]);
            spawned.Clear();
        }
    }

    static async GameTask Part(string name, Func<GameTask> part)
    {
        try { await part(); }
        catch (Exception e)
        {
            Log.Error(name, e);
            check($"{name}: {e.Message}", false);
        }
    }

    static ItemDef? First(TagFirearmAction action) =>
        GameItems.With<ItemFirearmDef>().FirstOrDefault(i => i.GetProperty<ItemFirearmDef>()!.Action == action);

    static FirearmBase? Spawn(ItemDef? item)
    {
        if (item == null || GameItems.SpawnInFront(item, 1) is not { } made) return null;
        GcHandle.KeepForever(made);
        spawned.Add(made);
        if (made.GetComponent<UnityEngine.Rigidbody>() is { } body) body.isKinematic = true;
        FirearmBase? gun = made.GetComponentInChildren<FirearmBase>();
        if (gun != null) GcHandle.KeepForever(gun);
        return gun;
    }

    static async GameTask Which()
    {
        foreach (TagFirearmAction action in new[] { TagFirearmAction.BoltAction, TagFirearmAction.PumpAction, TagFirearmAction.LeverAction, TagFirearmAction.BreakAction,
            TagFirearmAction.FallingBlock, TagFirearmAction.RollingBlock, TagFirearmAction.Trapdoor })
        {
            ItemDef? item = First(action);
            FirearmBase? gun = Spawn(item);
            Log.Info($"{action}: {item?.name ?? "none"}, {gun?.Class.Name}, {gun?.GetBarrels()?.Length} barrels, {gun?.GetInternalMagazines()?.Length ?? 0} fixed magazines");
            if (gun?.gameObject is { } go) UnityEngine.Object.Destroy(go);
            await GameTask.Seconds(0.1f);
        }
    }

    static async GameTask Bolt()
    {
        ItemDef item = GameItems.With<ItemFirearmDef>().First(i => i.GetProperty<ItemFirearmDef>()!.Action == TagFirearmAction.BoltAction);
        FirearmBase any = Spawn(item)!;
        BoltActionFirearm gun = any.GetComponent<BoltActionFirearm>()!;
        BoltAction bolt = gun.boltAction!;
        Hammer hammer = gun.hammers!.get_Item(0)!;
        Chamber chamber = gun.GetBarrel(0)!.chamber!;
        await GameTask.Seconds(0.3f);
        int filled = GameGuns.FillUp(gun);
        Log.Info($"{item.name}: filled {filled}, magazine {gun.magazineType}, cocks {bolt.cockingType}; bolt pulled {bolt.boltPullNrm:0.00}, unlocked {bolt.boltUnlockNrm:0.00}, locked {bolt.Locked}; safety {gun.hasSafety}, on {gun.IsSafetyEngaged()}");

        gun.SetSafetyEngaged(false);
        gun.SetHammerCocked(true);
        await GameTask.Seconds(0.3f);
        float up = hammer.PosNrm;
        bool cocked = gun.IsCocked();
        hammer.SetPosition(0);
        float down = hammer.PosNrm;
        await GameTask.Seconds(0.3f);
        Log.Info($"hammer: cocked {up:0.00} (CockedPos {hammer.CockedPos:0.00}, needs {hammer._thresholdToFire:0.00}), IsCocked {cocked}; SetPosition(0) {down:0.00}, IsCocked {gun.IsCocked()}");
        check("a bolt-action's hammer: SetHammerCocked(true) cocks it, SetPosition(0) uncocks it", cocked && hammer.IsCocked == false && !gun.IsCocked() && down == 0);

        gun.HammerImpact(0, false);
        await GameTask.Seconds(0.1f);
        bool held = chamber.LoadedRound() is { fired: false };
        gun.HammerImpact(0, true);
        await GameTask.Seconds(0.1f);
        bool shot = chamber.LoadedRound() is { fired: true };
        Log.Info($"HammerImpact: with false still live {held}, with true fired {shot}");
        check("BoltActionFirearm.HammerImpact fires only with true", held && shot);

        if (gun.hasSafety)
        {
            gun.SetSafetyEngaged(true);
            await GameTask.Seconds(0.3f);
            bool on = gun.IsSafetyEngaged();
            float at = gun.safety!.Pos;
            gun.safety.SetPos(0);
            bool off0 = gun.IsSafetyEngaged();
            gun.safety.SetPos(1);
            bool off1 = gun.IsSafetyEngaged();
            await GameTask.Seconds(0.3f);
            Log.Info($"safety: SetSafetyEngaged(true) {on} at {at:0.00}; SetPos(0): on {off0}, SetPos(1): on {off1}, later {gun.IsSafetyEngaged()}");
            check("Safety.SetPos turns it on and off", on && off0 != off1);
            gun.SetSafetyEngaged(false);
        }

        if (gun.GetInternalMagazine(0)?.Magazine is { } inside)
        {
            while (inside.RoundCount() > 0) inside.RoundHolder!.RemoveRound(0);
            int empty = inside.RoundCount();
            gun.LoadInternalMagazine(chamber.LoadedRound()!.def);
            Log.Info($"LoadInternalMagazine: {empty} -> {inside.RoundCount()} of {inside.RoundContainers![0]!.Capacity}");
            check("LoadInternalMagazine fills the fixed magazine", empty == 0 && inside.RoundCount() == inside.RoundContainers[0]!.Capacity);
        }
        else Log.Info("NOT TESTED: LoadInternalMagazine, no fixed magazine");

        Log.Info($"TryQuickbolt with nobody holding it: {bolt.TryQuickbolt()}; grips that allow it: {bolt.quickboltableForegrips?.Length ?? 0}");
    }

    static async GameTask Break()
    {
        ItemDef? item = null;
        BreachLoadingFirearm? gun = null;
        foreach (ItemDef i in GameItems.With<ItemFirearmDef>().Where(i => i.GetProperty<ItemFirearmDef>()!.Action == TagFirearmAction.BreakAction).Take(12))
        {
            FirearmBase? made = Spawn(i);
            if (made?.GetComponent<BreachLoadingFirearm>() is { } b && b.breakActionHinge != null && b.GetBarrels()?.Length == 2) (item, gun) = (i, b);
            if (gun != null) break;
            if (made?.gameObject is { } go) UnityEngine.Object.Destroy(go);
        }
        if (gun == null)
        {
            check("a break-action gun with two barrels", false);
            return;
        }
        GcHandle.KeepForever(gun);
        BreakActionHingePhysical hinge = gun.breakActionHinge!;
        Chamber[] chambers = gun.GetBarrels()!.Select(b => b!.chamber!).ToArray();
        string State() => $"locked {hinge.Locked}, open {hinge.HingePosNrm:0.00}, fully {hinge.IsFullyOpen}, IsActionOpen {gun.IsActionOpen()}";
        string Rounds() => string.Join(", ", chambers.Select(c => c.LoadedRound() is { } r ? r.fired ? "spent" : "live" : "empty"));
        await GameTask.Seconds(0.3f);
        int filled = GameGuns.FillUp(gun);
        Log.Info($"{item!.name}: filled {filled}, {gun.multiBarrelFireType}, {gun.hammers!.Count} hammers, ejector {hinge._ejectorType}, opening cocks {gun.breakActionCocksHammer}, hammerLocksTrigger {gun.hammerLocksTrigger}, with it open the trigger: {gun.triggerInteractionWhenOpen}; {State()}");

        string Hammers() => string.Join(", ", Enumerable.Range(0, gun.hammers.Count).Select(i => gun.hammers.get_Item(i)!).Select(h => $"{h.PosNrm:0.00} of {h.CockedPos:0.00} needs {h._thresholdToFire:0.00}"));
        Log.Info($"safety {gun.hasSafety}, on {gun.IsSafetyEngaged()}; hammers {Hammers()}; enabled {gun.enabled}; joint {(hinge.Joint == null ? "none" : "there")}, spring {hinge._hingeSpring}, torque {hinge._breakOpenTorque}, closes under {hinge._closeThreshold}");
        gun.SetSafetyEngaged(false);
        await GameTask.Seconds(0.3f);

        // It lay open once (run 168), and doesn't shoot like that.
        if (!hinge.Locked)
        {
            gun.SetHammerCocked(true);
            await GameTask.Seconds(0.2f);
            gun.HammerImpact(0, true);
            Log.Info($"it is open; HammerImpact(0) while open: {Rounds()}");
            hinge.Lock();
            await GameTask.Seconds(0.5f);
            Log.Info($"closed: {State()}");
        }

        // Each barrel by its number.
        gun.SetHammerCocked(true);
        await GameTask.Seconds(0.2f);
        Log.Info($"cocked: safety on {gun.IsSafetyEngaged()}, IsCocked {gun.IsCocked()}, hammers {Hammers()}");
        int next = gun.multiBarrelFireIndex;
        gun.HammerImpact(0, false);
        string none = Rounds();
        gun.HammerImpact(0, true);
        await GameTask.Seconds(0.1f);
        string one = Rounds();
        int then = gun.multiBarrelFireIndex;
        Log.Info($"HammerImpact(0): with false {none}; with true {one}; next barrel {next} -> {then}");
        check("BreachLoadingFirearm.HammerImpact fires one barrel, only with true", none == "live, live" && one.Contains("spent") && one.Contains("live"));

        hinge.Unlock();
        bool atOnce = gun.IsActionOpen();
        await GameTask.Seconds(0.3f);
        Log.Info($"Unlock: open at once {atOnce}, then {State()}");
        check("Unlock alone: a closed gun locks again", atOnce && hinge.Locked && !gun.IsActionOpen());

        // Turned a bit each frame, as a hand would. By itself it falls shut: nobody holds the gun.
        gun.SetHammerCocked(true);
        await GameTask.Seconds(0.2f);
        float at = 0;
        GameTimer turning = GameLoop.Every(0, () =>
        {
            at = System.Math.Min(at + 2, hinge._maxAngle);
            hinge.Unlock();
            hinge.SetHingeAngle(at);
        });
        await GameTask.Seconds(0.7f);
        float open = hinge.HingePosNrm;
        bool canPull = gun.CanPullTrigger();
        Log.Info($"turned each frame: {State()}; {Rounds()}; can pull {canPull}, hammers {Hammers()}, next barrel {gun.multiBarrelFireIndex}");
        check("a break-action gun opens when its hinge is turned each frame", open > 0.9f && hinge.IsFullyOpen && gun.IsActionOpen());
        turning.Stop();
        hinge.Lock();
        bool lockedOpen = hinge.Locked;
        string locked = State();
        await GameTask.Seconds(0.5f);
        Log.Info($"Lock at {open:0.00}: at once {locked}; later {State()}; {Rounds()}");
        check("Lock closes it from there", lockedOpen && hinge.Locked && hinge.HingePosNrm < 0.05f && !gun.IsActionOpen());

        // HammerImpact is for one hammer, so it fires one barrel also with All.
        GameGuns.FillUp(gun);
        string full = Rounds();
        FirearmBase_MultiBarrelFireType own = gun.multiBarrelFireType;
        gun.multiBarrelFireType = FirearmBase_MultiBarrelFireType.All;
        gun.HammerImpact(0, true);
        await GameTask.Seconds(0.1f);
        string first = Rounds();
        gun.HammerImpact(1, true);
        await GameTask.Seconds(0.1f);
        Log.Info($"multiBarrelFireType All: {full} -> HammerImpact(0) {first} -> HammerImpact(1) {Rounds()}");
        gun.multiBarrelFireType = own;
        check("with multiBarrelFireType All, HammerImpact still fires only its own barrel", full == "live, live" && first == "spent, live" && Rounds() == "spent, spent");
    }

    static async GameTask Cylinder()
    {
        FirearmBase? any = Spawn(First(TagFirearmAction.DoubleActionRevolver));
        Revolver gun = any!.GetComponent<Revolver>()!;
        Revolver_RevolverCylinder cylinder = gun.Cylinder!;
        await GameTask.Seconds(0.3f);
        GameGuns.FillUp(gun);
        Log.Info($"cylinder of {cylinder.chambers!.Length}: at {cylinder.cylinderPosNrm:0.00}, chamber {cylinder.ChamberIndex}, spun {cylinder.CylinderSpinPosNrm:0.00}, locked {cylinder.IsLocked()}, gun spinning {gun.IsSpinning}, just loaded {gun.justLoadedRounds}");
        var seen = new List<string>();
        bool right = true;
        foreach (float pos in new[] { 0, 1, 2, 0.5f, 0 })
        {
            gun.SetCylinderPos(pos);
            string now = $"{cylinder.cylinderPosNrm:0.00} chamber {cylinder.ChamberIndex}";
            await GameTask.Seconds(0.2f);
            right &= cylinder.ChamberIndex == (int)pos && cylinder.cylinderPosNrm == pos;
            seen.Add($"{pos}: {now}, later {cylinder.cylinderPosNrm:0.00} chamber {cylinder.ChamberIndex} locked {cylinder.IsLocked()}");
        }
        Log.Info($"SetCylinderPos {string.Join("; ", seen)}");
        check("Revolver.SetCylinderPos turns it to the chamber of that number, and it stays", right);
    }
}
