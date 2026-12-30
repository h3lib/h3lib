using System;
using System.Collections.Generic;
using System.Linq;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using H3Lib;
using H3Lib.Unity;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// Picking up, dropping, guns that appear and magazines that go in and out. Asked for in OnLoad, before there is a player.
static class ItemEvents
{
    static readonly List<(string What, nint Thing)> heard = [];

    public static void Listen()
    {
        GameItems.WhenPickedUp((thing, hand) => heard.Add(($"up {hand}", thing.Ptr)));
        GameItems.WhenPickedUp((_, _) => throw new InvalidOperationException("on purpose, for a pick-up"));
        GameItems.WhenDropped((thing, hand) => heard.Add(($"down {hand}", thing.Ptr)));
        GameGuns.WhenAppears(gun => heard.Add(("gun", gun.Ptr)));
        GameGuns.WhenAppears(_ => throw new InvalidOperationException("on purpose, for a gun"));
        GameGuns.WhenMagazineIn((gun, magazine) => heard.Add(($"in {magazine.Ptr}", gun.Ptr)));
        GameGuns.WhenMagazineOut((gun, magazine) => heard.Add(($"out {magazine.Ptr}", gun.Ptr)));
    }

    static string For(nint thing) => string.Join(", ", heard.Where(h => h.Thing == thing).Select(h => h.What));

    public static void Run(Action<string, bool> check) => GameTask.Run(() => Tests(check));

    static async GameTask Tests(Action<string, bool> check)
    {
        List<UnityEngine.GameObject> spawned = [];
        try
        {
            int before = heard.Count(h => h.What == "gun");
            ItemDef ak = GameItems.Find("ak74")!;
            UnityEngine.GameObject made = GameItems.SpawnInFront(ak, 1)!, twin = GameItems.SpawnInFront(ak, 2)!;
            foreach (UnityEngine.GameObject o in new[] { made, twin })
            {
                GcHandle.KeepForever(o);
                spawned.Add(o);
                o.GetComponent<UnityEngine.Rigidbody>()!.isKinematic = true;
            }
            FirearmBase gun = made.GetComponentInChildren<FirearmBase>()!, other = twin.GetComponentInChildren<FirearmBase>()!;
            GcHandle.KeepForever(gun);
            GcHandle.KeepForever(other);
            await GameTask.Seconds(0.8f);
            // The hub's own guns are in lockers and on the belt, switched off, so there may be none before.
            check($"guns that were there: {before}; the new ones: '{For(gun)}', '{For(other)}'", For(gun) == "gun" && For(other) == "gun");

            made.SetActive(false);
            await GameTask.Seconds(0.8f);
            made.SetActive(true);
            await GameTask.Seconds(0.8f);
            check($"switched off and on, it isn't new: '{For(gun)}'", For(gun) == "gun");

            int late = 0, lateOther = 0;
            GameListener one = GameGuns.WhenAppears(g => { if (g == gun) late++; else lateOther++; });
            await GameTask.Seconds(0.8f);
            check($"one who asks late hears of those there: {late}, and {lateOther} others", late == 1 && lateOther > 0);
            one.Stop();

            Interactable thing = gun.interactable!;
            GcHandle.KeepForever(thing);
            nint root = thing.gameObject!.Ptr;
            foreach (ControllerHand side in new[] { ControllerHand.Right, ControllerHand.Left })
            {
                heard.Clear();
                InteractionHand hand = Player.I!.GetInteractionHand((Input_XRHand)side)!;
                hand.ForceGrab(thing, null, InteractionHand_GrabInput.Grip);
                string up = For(root);
                hand.ForceDrop();
                await GameTask.Seconds(0.2f);
                check($"in the {side} hand: '{up}', then '{For(root)}'", up == $"up {side}" && For(root) == $"up {side}, down {side}");
            }

            heard.Clear();
            Magazine magazine = GameGuns.AddMagazine(gun)!;
            GcHandle.KeepForever(magazine);
            spawned.Add(magazine.gameObject!);
            GcHandle.KeepForever(spawned[^1]);
            await GameTask.Seconds(0.5f);
            string put = For(gun);
            gun.GetMagazineWell(0)!.RemoveMagazine(false, false, false);
            await GameTask.Seconds(0.5f);
            check($"a magazine: '{put.Replace($"{magazine.Ptr}", "it")}', then '{For(gun).Replace($"{magazine.Ptr}", "it")}'",
                put == $"in {magazine.Ptr}" && For(gun) == $"in {magazine.Ptr}, out {magazine.Ptr}");
            // The game sometimes says it twice by itself; here it always does.
            gun.GetMagazineWell(0)!.OnMagazineRemove!.Invoke(magazine);
            check($"said twice, told once: '{For(gun).Replace($"{magazine.Ptr}", "it")}'", For(gun) == $"in {magazine.Ptr}, out {magazine.Ptr}");
            heard.Clear();
            Magazine next = GameGuns.AddMagazine(gun)!;
            GcHandle.KeepForever(next);
            spawned.Add(next.gameObject!);
            GcHandle.KeepForever(spawned[^1]);
            await GameTask.Seconds(0.5f);
            gun.GetMagazineWell(0)!.RemoveMagazine(false, false, false);
            await GameTask.Seconds(0.5f);
            check($"the next one is told too: '{For(gun).Replace($"{next.Ptr}", "it")}'", For(gun) == $"in {next.Ptr}, out {next.Ptr}");
            check($"the other gun heard nothing: '{For(other)}'", For(other) == "");
        }
        catch (Exception e)
        {
            Log.Error("item events", e);
            check($"item events: {e.Message}", false);
        }
        finally
        {
            foreach (UnityEngine.GameObject o in spawned)
                if (o != null) UnityEngine.Object.Destroy(o);
        }
    }
}
