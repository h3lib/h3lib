using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// GameGuns: loads an AK and shoots it, as it is, slowed down, without recoil and with infinite ammo. Then a revolver.
static class GunTests
{
    static readonly List<(nint Gun, bool Held)> heard = [];

    public static void Listen()
    {
        GameGuns.WhenFired((gun, held) => heard.Add((gun, held)));
        GameGuns.WhenFired((_, _) => throw new InvalidOperationException("on purpose, for a shot"));
    }

    // What the gun did after a shot.
    sealed class Watcher
    {
        public float Cycle, Kick;   // seconds until the bolt was back; the most the recoil moved it
        readonly GameTimer _timer;
        readonly float _start = UnityEngine.Time.time;

        public Watcher(FirearmBase gun)
        {
            Look(gun);
            _timer = GameLoop.Every(0, () => Look(gun));
        }

        void Look(FirearmBase gun)
        {
            if (gun.GetCyclicBolt(0) is { } bolt && bolt.PosNrm > 0.02f) Cycle = UnityEngine.Time.time - _start;
            if (gun.recoil?._recoilLinear is not { } moved) return;
            Vector3 p = moved.position, v = moved.velocity;
            Kick = MathF.Max(Kick, MathF.Sqrt(p.x * p.x + p.y * p.y + p.z * p.z) + 0.01f * MathF.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z));
        }

        public void Stop() => _timer.Stop();
    }

    static Watcher Shoot(FirearmBase gun, bool grab)
    {
        // Nobody squeezes the grip, so the hand drops it again soon.
        if (grab) Player.I!.RightInteractionHand!.ForceGrab(gun.interactable, null, InteractionHand_GrabInput.Grip);
        heard.Clear();
        var barrel = gun.GetBarrel(0)!;
        gun.Fire(barrel.chamber, barrel);
        if (grab)
        {
            bool now = gun.IsHeld();
            GameLoop.After(0, () => Log.Info($"held when it was shot {now}, a frame later {gun.IsHeld()}"));
        }
        return new Watcher(gun);
    }

    static string Heard(FirearmBase gun) => string.Join(", ", heard.Where(h => h.Gun == gun.Ptr).Select(h => h.Held ? "held" : "not held"));

    public static void Run(Action<string, bool> check)
    {
        UnityEngine.GameObject made = GameItems.SpawnInFront(GameItems.Find("ak74")!, 1)!;
        FirearmBase gun = made.GetComponentInChildren<FirearmBase>()!;
        GcHandle.KeepForever(gun);
        check($"a new gun: {GameGuns.Rounds(gun)} rounds, {GameGuns.Round(gun)?.name}, loaded {GameGuns.IsLoaded(gun)}",
            GameGuns.Rounds(gun) == 0 && GameGuns.Round(gun) == null && !GameGuns.IsLoaded(gun));

        Magazine? magazine = GameGuns.AddMagazine(gun);
        MagazineWell well = gun.GetMagazineWell(0)!;
        check($"magazine: {(magazine == null ? "none" : GameItems.Of(magazine.gameObject!)?.name)}, in {magazine?.IsInserted}, locked {well.HasLockedMagazine}, at {well.MagazineInsertPosNrm:0.00}",
            magazine != null && well.CurrentMagazine == magazine && well.HasLockedMagazine);
        if (magazine == null) return;
        GcHandle.KeepForever(magazine);
        check("no second magazine", GameGuns.AddMagazine(gun) == null);

        var container = magazine.RoundContainers![0]!;
        Log.Info($"holds {container.Capacity}, by length {container.UseLengthBasedCapacity}; blocked from loading {magazine.BlockedFromLoading()}; action open {gun.IsActionOpen()}, cocked {gun.IsCocked()}");
        int filled = GameGuns.FillUp(gun), full = GameGuns.Rounds(gun);
        check($"filled with {filled} of {GameGuns.Round(gun)?.name}: {full} in the gun, {magazine.RoundCount()} in the magazine, loaded {GameGuns.IsLoaded(gun)}, the game says {gun.IsLoaded()}",
            filled > 1 && full == filled && magazine.RoundCount() == full - 1 && GameGuns.IsLoaded(gun) && gun.IsLoaded());
        check("already full", GameGuns.FillUp(gun) == 0 && GameGuns.Rounds(gun) == full);

        // FillUp adds at the end that the bolt doesn't take from.
        nint first = magazine.RoundHolder!.GetRound(0)!;
        RoundData taken = magazine.RoundHolder.RemoveRound(true)!;
        check($"the top round is number 0: {taken.Ptr == first}", taken.Ptr == first);
        magazine.RoundHolder.LoadRound(taken, 0);

        Modes(check, gun);
        check($"nothing changed yet: rate {GameGuns.FireRate(gun)}, recoil {GameGuns.Recoil(gun)}, infinite {GameGuns.HasInfiniteAmmo(gun)}",
            GameGuns.FireRate(gun) == 1 && GameGuns.Recoil(gun) == 1 && !GameGuns.HasInfiniteAmmo(gun));
        float rate = gun.GetComponent<SelfLoadingFirearm>()!.timescale, recoil = gun.recoil!.recoilFactor;
        Log.Info($"the gun's own: timescale {rate}, recoil factor {recoil}");

        // Safe holds the bolt of an AK shut, so it would shoot once and not load again.
        GameGuns.SetMode(gun, FireMode.SemiAuto);

        // The first ones after the button test, which pulls the right trigger.
        Watcher normal = null!, slow = null!, soft = null!;
        FirearmBase? inRight = null, inLeft = null;
        GameLoop.After(1.8f, () =>
        {
            normal = Shoot(gun, grab: true);
            inRight = GameGuns.Held(ControllerHand.Right);
            inLeft = GameGuns.Held(ControllerHand.Left);
        });
        GameLoop.After(2.4f, () =>
        {
            normal.Stop();
            check($"in the hands: left {inLeft?.name}, right {inRight?.name}", inRight == gun && inLeft == null);
            check($"heard a shot: {Heard(gun)}", Heard(gun) == "held");
            check($"after it: {GameGuns.Rounds(gun)} of {full} rounds, loaded again {GameGuns.IsLoaded(gun)}, bolt back after {normal.Cycle:0.000} s",
                GameGuns.Rounds(gun) == full - 1 && GameGuns.IsLoaded(gun) && normal.Cycle > 0);
            GameGuns.SetFireRate(gun, 0.1f);
            slow = Shoot(gun, grab: false);
        });
        GameLoop.After(4.4f, () =>
        {
            slow.Stop();
            check($"a tenth of the fire rate ({GameGuns.FireRate(gun):0.00}): bolt back after {slow.Cycle:0.000} s; heard {Heard(gun)}",
                slow.Cycle > normal.Cycle * 4 && Heard(gun) == "not held");
            GameGuns.SetFireRate(gun, 1);
            GameGuns.SetRecoil(gun, 0);
            soft = Shoot(gun, grab: true);
        });
        int before = 0;
        GameLoop.After(5, () =>
        {
            soft.Stop();
            string kick = $"recoil {GameGuns.Recoil(gun)}: moved {soft.Kick:0.0000}, with its own {normal.Kick:0.0000}";
            // Without a real hand gripping it, the game may not move the gun at all.
            if (normal.Kick > 0) check(kick, soft.Kick < normal.Kick * 0.1f);
            else Log.Info($"NOT TESTED: {kick}");
            before = GameGuns.Rounds(gun);
            GameGuns.SetInfiniteAmmo(gun, true);
            Shoot(gun, grab: false).Stop();
        });
        FirearmBase? revolver = null;
        int loaded = 0;
        GameLoop.After(5.6f, () =>
        {
            check($"infinite ammo: {before} rounds before, {GameGuns.Rounds(gun)} after a shot", before < full - 1 && GameGuns.Rounds(gun) >= full - 1);   // the bolt takes one after the refill
            GameGuns.Restore(gun);
            check("put back", !GameGuns.HasInfiniteAmmo(gun) && GameGuns.Recoil(gun) == 1 && gun.recoil!.recoilFactor == recoil && gun.GetComponent<SelfLoadingFirearm>()!.timescale == rate);
            GameGuns.Restore(gun);

            ItemDef item = GameItems.With<ItemFirearmDef>().First(i => i.GetProperty<ItemFirearmDef>()!.Action is TagFirearmAction.DoubleActionRevolver);
            revolver = GameItems.SpawnInFront(item, 1)!.GetComponentInChildren<FirearmBase>()!;
            GcHandle.KeepForever(revolver);
            loaded = GameGuns.FillUp(revolver);
            check($"{item.name}, {revolver.Class.Name}: filled with {loaded} of {GameGuns.Round(revolver)?.name}", loaded > 1 && GameGuns.Rounds(revolver) == loaded && GameGuns.AddMagazine(revolver) == null);
            check($"it has no other mode: {string.Join(", ", GameGuns.Modes(revolver))}; fire rate can't change", GameGuns.Modes(revolver).Count == 1 && !GameGuns.SetFireRate(revolver, 2));
            Shoot(revolver, grab: false).Stop();
        });
        GameLoop.After(7, () =>
        {
            check($"after a shot {GameGuns.Rounds(revolver!)} of {loaded}; heard {Heard(revolver!)}", GameGuns.Rounds(revolver!) == loaded - 1 && Heard(revolver!) == "not held");
            GameGuns.SetInfiniteAmmo(revolver!, true);
            Shoot(revolver!, grab: false).Stop();
        });
        GameLoop.After(7.6f, () =>
        {
            check($"with infinite ammo {GameGuns.Rounds(revolver!)} of {loaded}", GameGuns.Rounds(revolver!) == loaded);
            GameGuns.Restore(revolver!);
            UnityEngine.Object.Destroy(revolver!.gameObject);
            UnityEngine.Object.Destroy(magazine.gameObject);
            UnityEngine.Object.Destroy(made);
        });
    }

    static void Modes(Action<string, bool> check, FirearmBase gun)
    {
        List<FireMode> modes = GameGuns.Modes(gun);
        FireMode was = GameGuns.Mode(gun);
        var got = new List<FireMode>();
        foreach (FireMode mode in modes)
        {
            GameGuns.SetMode(gun, mode);
            got.Add(GameGuns.Mode(gun));
        }
        check($"modes: {string.Join(", ", modes)}, set to {string.Join(", ", got)}", modes.Contains(FireMode.FullAuto) && modes.Contains(FireMode.SemiAuto) && got.SequenceEqual(modes));
        check("no burst", !GameGuns.SetMode(gun, FireMode.Burst));
        GameGuns.Restore(gun);
        check($"back to {was}", GameGuns.Mode(gun) == was);
    }
}
