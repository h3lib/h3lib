using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// Fires real guns without a player: the hub's belt and lockers hold a few loaded ones, switched off.
static unsafe class Guns
{
    static FirearmBase? inHand, other;
    static InteractionHand? hand;
    static Il2CppObject? roundHand, roundOther;   // the item each one fires

    static List<FirearmBase> Loaded()
    {
        nint a = UnityEngine.Object.FindObjectsOfType(FirearmBase.GameClass.TypeObject, true);
        var guns = new List<FirearmBase>();
        for (int i = 0; i < Il2Cpp.ArrayLength(a); i++)
        {
            var gun = new FirearmBase(Il2Cpp.ArrayData<nint>(a)[i]);
            try
            {
                if (gun.IsLoaded() && gun.GetBarrel(0)?.chamber?.LoadedRound() != null) guns.Add(gun);
            }
            catch (Il2CppException)
            {
                // Some prefabs aren't set up and can't answer.
            }
        }
        return guns;
    }

    static Il2CppObject RoundItem(FirearmBase gun) => gun.GetBarrel(0)!.chamber!.LoadedRound()!.def!;

    // bolt: one that loads itself, with another of those beside it.
    public static void Grab(bool bolt = false)
    {
        List<FirearmBase> guns = Loaded();
        if (bolt) guns = [.. guns.OrderByDescending(GameGuns.HasBolt)];
        Log.Info($"loaded guns: {string.Join(", ", guns.Select(g => g.name))}");
        inHand = guns[0];
        other = guns.Count > 1 ? guns[1] : null;
        GcHandle.KeepForever(inHand);
        GcHandle.KeepForever(other);
        GcHandle.KeepForever(roundHand = RoundItem(inHand));
        if (other != null) GcHandle.KeepForever(roundOther = RoundItem(other));

        nint players = UnityEngine.Object.FindObjectsOfType(Player.GameClass.TypeObject, true);
        hand = new Player(Il2Cpp.ArrayData<nint>(players)[0]).RightInteractionHand!;
        if (Pc.Is) Pc.WakeHand(hand);
        foreach (FirearmBase? gun in new[] { inHand, other })
        {
            if (gun == null) continue;
            gun.transform!.SetParent(null, true);
            gun.gameObject!.SetActive(true);
            gun.transform.position = hand.transform!.position + new Vector3(0, gun == other ? 0.5f : 0, 0);
        }
        hand.ForceGrab(inHand.interactable, null, InteractionHand_GrabInput.Grip);
        Log.Info($"grabbed {inHand.name}: held {inHand.IsHeld()}; other {other?.name}: held {other?.IsHeld()}");
    }

    // Only what the game itself knows: another mod has its own copy of H3Lib, so our GameGuns can't say what it changed.
    // The real numbers in the gun that was grabbed, and in the other, which nobody should change.
    public static void Describe()
    {
        foreach (FirearmBase? gun in new[] { inHand, other })
        {
            if (gun == null) continue;
            var self = gun.GetComponent<SelfLoadingFirearm>();
            H3Game.Footlong.FirearmModules.CyclicBolt? bolt = self?.GetCyclicBolt(0);
            Log.Info($"{(gun == inHand ? "held" : "other")} {gun.name}: timescale {self?.timescale}, bolt {bolt?.mass}, spring {bolt?.mainSpring?.springConstant}, gas {gun.GetBarrel(0)?.gasPortFactor}, recoil {gun.recoil?.recoilFactor}, rounds {GameGuns.Rounds(gun)}");
        }
    }

    public static void Shoot(bool held)
    {
        FirearmBase gun = (held ? inHand : other) ?? throw new InvalidOperationException("no gun; !grab first");
        // Nobody squeezes the grip, so the hand has dropped it since.
        if (held && !gun.IsHeld()) hand!.ForceGrab(gun.interactable, null, InteractionHand_GrabInput.Grip);
        H3Game.Footlong.FirearmModules.Barrel barrel = gun.GetBarrel(0)!;
        var chamber = barrel.chamber!;
        Il2CppClass round = Il2CppClass.Find("Footlong", "RoundData");
        nint fresh = round.New();
        round.Method(".ctor", "Footlong.Content.ItemDef").Invoke(fresh, (held ? roundHand : roundOther)!);
        chamber.LoadRound(new RoundData(fresh), true);
        int before = gun.lastFireAudioFrame;
        gun.Fire(chamber, barrel);
        Log.Info($"fired {gun.name}, held {gun.IsHeld()}, last shot frame {before} -> {gun.lastFireAudioFrame}, now {UnityEngine.Time.frameCount}");
    }
}
