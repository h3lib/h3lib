using System;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using H3Game.Footlong.FirearmModules;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// A gun with a magazine in it can hang below a joined object, and the hand then holds that. What the player wears, and models by reference.
static class HeldTests
{
    public static void Run(Action<string, bool> check)
    {
        Wear(check);

        ItemDef item = GameItems.Find("S2000") ?? throw new InvalidOperationException("no S2000");
        UnityEngine.GameObject made = GameItems.SpawnInFront(item, 0.8f)!;
        FirearmBase gun = made.GetComponentInChildren<FirearmBase>(true)!;
        GcHandle.KeepForever(gun);
        InteractionHand hand = Player.I!.RightInteractionHand!;
        if (Pc.Is) Pc.WakeHand(hand);
        Magazine? magazine = GameGuns.AddMagazine(gun);
        check($"the S2000 has a magazine: {magazine?.name}", magazine != null);
        // A frame or more later the game has joined them, if it does.
        GameLoop.After(0.5f, () =>
        {
            CompoundRigidbody? joined = gun.GetComponentInParent<CompoundRigidbody>(true);
            Interactable? root = gun.interactable?.Root;
            Log.Info($"above the gun: {joined?.name}, the gun itself {joined?.gameObject == gun.gameObject}; its root {root?.name}; {Path(gun.transform)}");
            check("the gun is found from itself", GameGuns.Of(gun.gameObject!) == gun);
            if (joined != null) check($"and from {joined.name}", GameGuns.Of(joined.gameObject!) == gun);
            if (magazine != null) check("and from its magazine", GameGuns.Of(magazine.gameObject!) == gun);
            hand.ForceGrab(root ?? gun.interactable, null, InteractionHand_GrabInput.Grip);
            string? holds = hand.HoldingInteractable?.name;
            check($"in the hand is {holds}: the gun {GameGuns.Held(ControllerHand.Right)?.name}, the item {GameItems.Held(ControllerHand.Right)?.name}",
                holds != null && GameGuns.Held(ControllerHand.Right) == gun && GameItems.Held(ControllerHand.Right) == item);
            check("nothing in the other hand", GameGuns.Held(ControllerHand.Left) == null);
        });
        GameLoop.After(2, () => UnityEngine.Object.Destroy((gun.GetComponentInParent<CompoundRigidbody>(true)?.gameObject ?? made)));
    }

    static void Wear(Action<string, bool> check)
    {
        var worn = GamePlayer.Worn;
        Log.Info($"the player wears {string.Join(", ", worn.Select(w => $"{w.Item.name} ({w.Place})"))}");
        check($"wears {worn.Count} things, each in its own place", worn.Count > 0 && worn.All(w => w.Item.GetProperty<ItemWearableDef>()?.slot == w.Place));

        ItemWearableDef rig = GameItems.With<ItemWearableDef>().Select(i => i.GetProperty<ItemWearableDef>()!).First(d => d.slot == ItemWearableDef_Slot.Chest);
        UnityEngine.GameObject? model = GameContent.Load<UnityEngine.GameObject>(rig.sosigWornPrefab);
        check($"a rig's model for a Sosig: {model?.name}", model?.GetComponentInChildren<SosigWearable>(true) != null);
        check("the same again", GameContent.Load<UnityEngine.GameObject>(rig.sosigWornPrefab) == model);
        check("not as another kind", GameContent.Load<UnityEngine.Texture2D>(rig.sosigWornPrefab) == null);
        check("an empty one", GameContent.Load<UnityEngine.GameObject>(0) == null);
        ItemDef ak = GameItems.Find("ak74")!;
        check($"an item's prefab: {GameItems.Prefab(ak)?.name}", GameItems.Prefab(ak)?.GetComponentInChildren<FirearmBase>(true) != null);
    }

    static string Path(UnityEngine.Transform? at)
    {
        string path = "";
        for (; at != null; at = at.parent) path = at.name + (path == "" ? "" : "/" + path);
        return path;
    }
}
