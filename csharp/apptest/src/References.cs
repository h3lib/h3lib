using System;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using Footlong = H3Game.Footlong;
using ItemDef = H3Game.Footlong.Content.ItemDef;
using UnityEngine = H3Game.UnityEngine;
using VendOS = H3Game.Footlong.VendOS.VendOS;

namespace AppTest;

// GameRef, on references the game set up itself: the vendo's chip and the player's clothes.
static unsafe class References
{
    public static void Run(VendOS os, Action<string, bool> check)
    {
        int size = Il2Cpp.Api.class_value_size(Footlong.Vendo.GameClass.Field("_chipItem").Class.Ptr, null);
        check($"reference: {sizeof(GameRef<ItemDef>)} bytes, in the game {size}", size == sizeof(GameRef<ItemDef>));

        Footlong.Vendo vendo = os.Vendo!;
        GameRef<ItemDef> chip = vendo._chipItem;
        ItemDef? item = chip.Asset;
        check($"the vendo's chip: {chip}, {item?.name}", !chip.IsEmpty && item != null && item.Class.Name == "ItemDef" && item.RefId.RefId == chip.RefId);
        check("the same by id", GameRef<ItemDef>.To(chip.RefId!).Asset == item);
        check("an empty one", default(GameRef<ItemDef>).IsEmpty && $"{default(GameRef<ItemDef>)}" == "(empty)");

        var player = new Footlong.Player(GameArray<UnityEngine.Object?>.From(
            UnityEngine.Object.FindObjectsOfType(Footlong.Player.GameClass.TypeObject, true), GameItem.Object(UnityEngine.Object.From))![0]!);
        GameArray<GameRef<ItemDef>> clothes = player._basicWearables!.Length > 0 ? player._basicWearables : player._defaultWearables!;
        check($"clothes: {string.Join(", ", clothes.Select(c => c.Asset?.name))}", clothes.Length > 0 && clothes.All(c => c.IsEmpty || c.Asset != null));

        // Change both and put them back.
        vendo._chipItem = clothes[0];
        bool changed = vendo._chipItem.RefId == clothes[0].RefId;
        vendo._chipItem = chip;
        GameRef<ItemDef> first = clothes[0];
        clothes[0] = chip;
        changed &= clothes[0].Asset == item;
        clothes[0] = first;
        check("changed and put back", changed && vendo._chipItem.Asset == item && clothes[0].RefId == first.RefId);
        Spawn(vendo, item!, check);
    }

    // The game's own spawning: one item by its id and one gun from the list of all items.
    static void Spawn(Footlong.Vendo vendo, ItemDef chip, Action<string, bool> check)
    {
        GameList<ItemDef?> all = H3Game.Footlong.Content.ItemDb.AllItems!;
        check($"all items: {all.Count}, such as {string.Join(", ", all.Where((_, i) => i % 400 == 0).Select(i => i!.name))}", all.Count > 100 && all.Contains(chip));

        var guns = all.Where(i => i!.HasProperty(H3Game.Footlong.Content.ItemFirearmDef.GameClass.TypeObject)).ToList();
        check($"firearms: {guns.Count}, such as {string.Join(", ", guns.Take(5).Select(g => g!.name))}", guns.Count > 5 && guns.Count < all.Count);
        Vector3 at = vendo.transform!.position + Vector3.up * 3;
        foreach (ItemDef item in new[] { chip, guns[0]! })
        {
            UnityEngine.GameObject? made = Footlong.Items.SpawnItem(item, at, Quaternion.identity);
            bool ok = made != null && made.activeInHierarchy && Distance(made.transform!.position, at) < 0.5f;
            check($"spawned {item.name}: {made?.name}", ok);
            if (made != null) UnityEngine.Object.Destroy(made);
        }
    }

    static float Distance(Vector3 a, Vector3 b) => MathF.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y) + (a.z - b.z) * (a.z - b.z));
}
