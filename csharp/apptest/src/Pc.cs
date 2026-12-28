using System;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using VendOS = H3Game.Footlong.VendOS.VendOS;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// The game on PC (RETUBED), where Hook.Install doesn't work and tools/test-autohub, which walks to the vendo, isn't there.
static class Pc
{
    public static readonly bool Is = OperatingSystem.IsWindows();

    public static void Start(Action everyFrame)
    {
        Hook.After(Player.Methods.Update, (Player player) => everyFrame());
        int tries = 0;
        GameTimer walk = null!;
        walk = GameLoop.Every(5, () =>
        {
            if (Il2Cpp.ArrayLength(UnityEngine.Object.FindObjectsOfType(VendOS.GameClass.TypeObject, false)) > 0 || tries == 5)
            {
                Log.Info($"a vendo is on: {tries < 5}, after {tries} teleports");
                walk.Stop();
                return;
            }
            tries++;
            // Where test-autohub puts them.
            GamePlayer.Teleport(new Vector3(0.76f, 3.05f, 14.47f), new Vector3(-1, 0, 0));
        });
    }

    // Without a headset the game leaves the hands off, and a hand that never was on can't hold anything.
    public static void WakeHand(InteractionHand hand)
    {
        Log.Info($"the hand is on: {hand.gameObject!.activeInHierarchy}, enabled {hand.enabled}, knows its speed {hand.velocityEstimator?.velocitySamples != null}");
        for (UnityEngine.Transform? t = hand.transform; t != null; t = t.parent)
        {
            if (!t.gameObject!.activeSelf) Log.Info($"switching on {t.name}");
            t.gameObject.SetActive(true);
        }
        Log.Info($"now: {hand.gameObject.activeInHierarchy}, knows its speed {hand.velocityEstimator?.velocitySamples != null}");
    }
}
