using System;
using System.Linq;
using H3Lib;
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
    }
}
