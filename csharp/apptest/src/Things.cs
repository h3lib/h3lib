using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// GameItems and GameObjects: finds a gun, puts it in front of the player and in their hand.
static class Things
{
    public static void Run(Action<string, bool> check)
    {
        List<ItemDef> guns = GameItems.With<ItemFirearmDef>().ToList();
        Log.Info($"names: {string.Join(", ", guns.Take(8).Select(g => $"{g.name} = {GameItems.NameOf(g)}"))}");
        ItemDef ak = GameItems.Find("ak74")!;
        string shown = GameItems.NameOf(ak), id = ak.RefId.RefId!;
        check($"found by name, by '{shown}' and by {id}", ak.name == "AK74" && GameItems.Find(shown) == ak && GameItems.Find(id) == ak);
        check("no such item", GameItems.Find("no such thing") == null && GameItems.Find("extref://no/such") == null);
        check($"properties: a firearm {ak.GetProperty<ItemFirearmDef>()?.Class.Name}, not a round", ak.HasProperty<ItemFirearmDef>() && ak.GetProperty<ItemRoundDef>() == null);

        int before = GameObjects.All<FirearmBase>().Length;
        UnityEngine.GameObject made = GameItems.SpawnInFront(ak)!;
        Vector3 head = Player.I!.Head!.position, at = made.transform!.position;
        float away = MathF.Sqrt((at.x - head.x) * (at.x - head.x) + (at.z - head.z) * (at.z - head.z));
        check($"in front of the player: {away:0.00} m away, {head.y - at.y:0.00} m below the eyes", MathF.Abs(away - 0.5f) < 0.02f && MathF.Abs(head.y - at.y - 0.3f) < 0.02f);
        check("one more gun in the scene", GameObjects.All<FirearmBase>().Length == before + 1);

        FirearmBase gun = made.GetComponentInChildren<FirearmBase>()!;
        Log.Info($"the gun's own _itemDef: {gun._itemDef?.name ?? "none"}, {gun._itemDef?.Ptr:x} and {ak.Ptr:x}");
        check($"a gun: {gun.name}, {gun.Class.Name}", gun.gameObject == made);
        check($"no gun on the player: {Player.I.GetComponent<FirearmBase>()?.Ptr:x}", Player.I.GetComponent<FirearmBase>() == null);
        UnityEngine.Transform part = made.transform;
        while (part.childCount > 0) part = part.GetChild(0)!;
        check($"{part.name} is part of {GameItems.Of(part.gameObject!)?.name}, the player of nothing", GameItems.Of(part.gameObject!) == ak && GameItems.Of(Player.I.gameObject!) == null);

        InteractionHand hand = Player.I.RightInteractionHand!;
        var heard = new List<string>();
        GameListener grabbed = hand.ListenOnGrabbed((_, thing, _) => heard.Add($"grabbed {GameItems.Of(thing!.gameObject!)?.name}"));
        GameListener dropped = hand.ListenOnDropped((_, thing, _) => heard.Add($"dropped {GameItems.Of(thing!.gameObject!)?.name}"));
        check("empty hands", GameItems.Held(ControllerHand.Right) == null && GameItems.Held(ControllerHand.Left) == null);
        hand.ForceGrab(gun.interactable, null, InteractionHand_GrabInput.Grip);
        check($"in the right hand: {GameItems.Held(ControllerHand.Right)?.name}", GameItems.Held(ControllerHand.Right) == ak && GameItems.Held(ControllerHand.Left) == null);
        hand.ForceDrop();
        check($"heard: {string.Join(", ", heard)}", heard.SequenceEqual(["grabbed AK74", "dropped AK74"]) && GameItems.Held(ControllerHand.Right) == null);
        grabbed.Stop();
        dropped.Stop();
        UnityEngine.Object.Destroy(made);
    }
}
