using System;
using System.Collections.Generic;
using System.Linq;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using H3Game.Footlong.Serialization;
using H3Game.UnityEngine;
using H3Lib.Unity;

namespace H3Lib;

// The game's items: guns, magazines, rounds, clothes, junk.
//
//   GameItems.SpawnInFront(GameItems.Find("AK74")!);
//   var guns = GameItems.With<ItemFirearmDef>();
//   ItemDef? held = GameItems.Held(ControllerHand.Right);
//   GameItems.WhenPickedUp((thing, hand) => ...);   // and WhenDropped; from anywhere, OnLoad included
//
// The rest is for Unity's thread only.
public static class GameItems
{
    public static IEnumerable<ItemDef> All => ItemDb.AllItems?.Where(i => i != null).Select(i => i!) ?? [];

    // The items of a kind: ItemFirearmDef, ItemRoundDef, ItemMeleeWeaponDef, ItemWearableDef, ...
    public static IEnumerable<ItemDef> With<T>() where T : ItemDefProperty, IWrapper<T> => All.Where(i => i.HasProperty<T>());

    // By its id (extref://...), the game's name for it (AK74) or the one players see. Capitals don't matter.
    public static ItemDef? Find(string name)
    {
        bool Is(string? s) => string.Equals(s, name, StringComparison.OrdinalIgnoreCase);
        if (name.Contains("://")) return All.FirstOrDefault(i => Is(i.RefId.RefId));
        return All.FirstOrDefault(i => Is(i.name)) ?? All.FirstOrDefault(i => Is(NameOf(i)));
    }

    // The name in the game's item spawner; items that aren't in it only have the game's own.
    public static string NameOf(ItemDef item)
    {
        string? shown = item.GetProperty<ItemSpawnerDef>()?.ItemName;
        return string.IsNullOrEmpty(shown) ? item.name ?? "" : shown;
    }

    // The first time takes a moment, while the game loads the item.
    public static GameObject? Spawn(ItemDef item, Vector3 position) => Spawn(item, position, Quaternion.identity);
    public static GameObject? Spawn(ItemDef item, Vector3 position, Quaternion rotation) => Items.SpawnItem(item, position, rotation);

    // At arm's length in front of the player's chest. Null while there is no player.
    public static GameObject? SpawnInFront(ItemDef item, float distance = 0.5f)
    {
        Transform? head = Player.I?.Head;
        if (head == null) return null;
        Vector3 ahead = head.forward;
        float flat = MathF.Sqrt(ahead.x * ahead.x + ahead.z * ahead.z);
        // Looking straight up or down there is no "in front"; the top of the head or chin points there.
        if (flat < 0.1f)
        {
            ahead = ahead.y > 0 ? -head.up : head.up;
            flat = MathF.Sqrt(ahead.x * ahead.x + ahead.z * ahead.z);
        }
        ahead = new Vector3(ahead.x / flat, 0, ahead.z / flat);
        return Spawn(item, head.position + ahead * distance - Vector3.up * 0.3f);
    }

    // The game puts what lies around in the hub into the player's storage, so what a mod spawns there can end up in
    // the save. This keeps a thing out of it.
    public static void KeepOutOfStorage(GameObject thing) => DoNotAutoStore.AddTo(thing);

    // Which item an object in the world is, or is a part of. Null for scenery.
    public static ItemDef? Of(GameObject thing) =>
        ItemDef.From(thing.GetComponentInParent<SerializableObjectRoot>(true)?._itemDef.Asset);

    // The object the game copies to make this item. Look at it, but don't change it: every new one would have the change.
    // The first time the game may have to load it, and it stays loaded.
    public static GameObject? Prefab(ItemDef item) => GameContent.Load<GameObject>(item.Prefab);

    // What the player has in that hand. Null for nothing, and for things that aren't items, such as a lever.
    public static ItemDef? Held(ControllerHand hand)
    {
        Interactable? thing = Player.I?.GetInteractionHand((Input_XRHand)hand)?.HoldingInteractable;
        if (thing == null) return null;
        return Of(thing.gameObject!) ?? (GameGuns.Of(thing.gameObject!) is { } gun ? Of(gun.gameObject!) : null);
    }

    // --- events ------------------------------------------------------------------------------------

    static readonly object adding = new();
    static volatile Action<GameObject, ControllerHand>[] pickedUp = [], dropped = [];
    static readonly List<GameListener> hands = [];
    static bool watching;

    // Each time a hand takes something, by the player or by the game. Also a second hand on the same thing, and things
    // that aren't items, such as a door handle: Of(thing) tells which item it is. For a gun held by a part of it, the
    // thing is that part, and for one with something on it the joined object above both: GameGuns.Of(thing) is the gun.
    public static GameListener WhenPickedUp(Action<GameObject, ControllerHand> action)
    {
        lock (adding) pickedUp = [.. pickedUp, action];
        Watch();
        return new GameListener { Undo = () => { lock (adding) pickedUp = GameLoop.Without(pickedUp, action); } };
    }

    // The same for letting go, also into a pocket.
    public static GameListener WhenDropped(Action<GameObject, ControllerHand> action)
    {
        lock (adding) dropped = [.. dropped, action];
        Watch();
        return new GameListener { Undo = () => { lock (adding) dropped = GameLoop.Without(dropped, action); } };
    }

    static void Watch()
    {
        lock (adding)
        {
            if (watching) return;
            watching = true;
        }
        GameLoop.WhenPlayerAppears(player =>
        {
            foreach (GameListener old in hands) old.Stop();   // the last player's
            hands.Clear();
            foreach (ControllerHand side in new[] { ControllerHand.Left, ControllerHand.Right })
            {
                if (player.GetInteractionHand((Input_XRHand)side) is not { } hand) continue;
                hands.Add(hand.ListenOnGrabbed((_, thing, _) => Tell("when something was picked up", pickedUp, thing, side)));
                hands.Add(hand.ListenOnDropped((_, thing, _) => Tell("when something was dropped", dropped, thing, side)));
            }
        });
    }

    static void Tell(string where, Action<GameObject, ControllerHand>[] actions, Interactable? thing, ControllerHand hand)
    {
        if (!thing.IsAlive()) return;
        foreach (Action<GameObject, ControllerHand> action in actions)
        {
            try
            {
                action(thing.gameObject!, hand);
            }
            catch (Exception e)
            {
                Log.Error(where, e);
            }
        }
    }
}
