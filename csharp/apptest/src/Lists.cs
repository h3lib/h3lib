using System;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using Footlong = H3Game.Footlong;
using UnityEngine = H3Game.UnityEngine;
using VendOS = H3Game.Footlong.VendOS.VendOS;

namespace AppTest;

// GameArray and GameList, on the game's own list and array classes.
static unsafe class Lists
{
    // A new, empty list of the kind this field holds.
    static nint NewList(Il2CppClass owner, string field)
    {
        Il2CppClass list = owner.Field(field).Class;
        nint made = list.New();
        GcHandle.KeepForever(made);
        list.Method(".ctor").Invoke(made);
        return made;
    }

    // Enough items that the list has to grow, then changes in the middle.
    static bool Works<T>(GameList<T> list, params T[] items)
    {
        T[] all = Enumerable.Range(0, 40).Select(i => items[i % items.Length]).ToArray();
        foreach (T item in all) list.Add(item);
        bool ok = list.Count == 40 && list.SequenceEqual(all);
        list.RemoveAt(1);
        list.Insert(0, items[1]);
        list[5] = items[2];
        var expected = all.ToList();
        expected.RemoveAt(1);
        expected.Insert(0, items[1]);
        expected[5] = items[2];
        ok &= list.SequenceEqual(expected);
        // Anything the garbage collector wasn't told about would be gone or replaced now.
        Il2Cpp.Api.gc_collect(2);
        for (int i = 0; i < 2000; i++) Il2Cpp.String("filling the memory " + i);
        ok &= list.SequenceEqual(expected);
        return ok;
    }

    static bool Throws(Action action)
    {
        try { action(); }
        catch (ArgumentOutOfRangeException) { return true; }
        return false;
    }

    public static void Run(VendOS os, Action<string, bool> check)
    {
        nint ints = NewList(Footlong.BoxGridRenderer.GameClass, "_resizeTriangles");
        var numbers = GameList<int>.From(ints, GameItem.Value<int>())!;
        check("list of numbers", Works(numbers, 3, 1, 4));
        check("outside the list", Throws(() => _ = numbers[40]) && Throws(() => _ = numbers[-1]));
        numbers.Clear();
        check("cleared list", numbers.Count == 0 && !numbers.Any());

        var strings = GameList<string?>.From(NewList(Footlong.CHIP.GameClass, "StoredApps"), GameItem.String)!;
        check("list of text", Works(strings, "one", null, "drei äöü"));
        var vectors = GameList<Vector3>.From(NewList(Footlong.LevelLayoutUtils_SpacingEnforcer.GameClass, "positions"), GameItem.Value<Vector3>())!;
        check("list of vectors", Works(vectors, new Vector3(1, 2, 3), new Vector3(4, 5, 6), new Vector3(7, 8, 9)));
        var objects = GameList<UnityEngine.GameObject?>.From(NewList(H3Game.BladeMenu_OptionsCategory.GameClass, "currentOptions"), GameItem.Object(UnityEngine.GameObject.From))!;
        check("list of objects", Works(objects, os.gameObject, null, os._appContainer!.gameObject));

        // Structs with an object in them; new strings, which only the list holds.
        Il2CppClass owner = Footlong.ColliderBoundsCache.GameClass;
        var bounds = GameList<Footlong.ColliderBoundsCache_ColliderBounds>.From(NewList(owner, "colliderBounds"), GameItem.Struct<Footlong.ColliderBoundsCache_ColliderBounds>())!;
        int size = Il2Cpp.Api.class_value_size(owner.Nested("ColliderBounds").Ptr, null);
        check($"struct with an object: {sizeof(Footlong.ColliderBoundsCache_ColliderBounds)} bytes, in the game {size}", size == sizeof(Footlong.ColliderBoundsCache_ColliderBounds));
        for (int i = 0; i < 40; i++)
            bounds.Add(new Footlong.ColliderBoundsCache_ColliderBounds { __collider = Il2Cpp.String("added " + i) });
        for (int i = 0; i < 40; i += 2)
            bounds[i] = new Footlong.ColliderBoundsCache_ColliderBounds { __collider = Il2Cpp.String("stored " + i) };
        Il2Cpp.Api.gc_collect(2);
        for (int i = 0; i < 2000; i++) Il2Cpp.String("filling the memory " + i);
        check("list of structs keeps their objects", bounds.Select((b, i) => Il2Cpp.ToManaged(b.__collider) == (i % 2 == 0 ? "stored " : "added ") + i).All(same => same));

        // The same with names and numbers; 40 of them make it grow, and removing some leaves holes.
        var counts = GameDictionary<string, int>.From(NewList(H3Game.Footlong.MagazineWell.GameClass, "magazineReleaseInteractionDict"), GameItem.String!, GameItem.Value<int>())!;
        for (int i = 0; i < 40; i++) counts["item " + i] = i;
        bool removed = counts.Remove("item 7") && counts.Remove("item 30") && !counts.Remove("item 7");
        counts["item 8"] = 800;
        check("dictionary", removed && counts.Count == 38 && counts["item 8"] == 800 && counts.ContainsKey("item 39") && !counts.ContainsKey("item 7")
            && counts.TryGetValue("item 12", out int twelve) && twelve == 12 && !counts.TryGetValue("item 30", out _));
        check("going through a dictionary", counts.Count() == 38 && counts.All(p => p.Key == "item " + (p.Value == 800 ? 8 : p.Value)) && counts.Values.Sum() == 780 - 37 - 8 + 800);
        bool missing = false;
        try { _ = counts["item 7"]; }
        catch (System.Collections.Generic.KeyNotFoundException) { missing = true; }
        check("a key that isn't there", missing);
        counts.Clear();
        check("cleared dictionary", counts.Count == 0 && !counts.Any());

        var set = GameSet<string?>.From(NewList(H3Game.Footlong.Magazine.GameClass, "magReleaseInteractionIDsHashset"), GameItem.String)!;
        for (int i = 0; i < 40; i++) set.Add("item " + i);
        check("set", !set.Add("item 3") && set.Remove("item 3") && !set.Contains("item 3") && set.Contains("item 4") && set.Count == 39
            && set.Count() == 39 && set.Distinct().Count() == 39);
        var ids = GameSet<int>.From(NewList(H3Game.Footlong.FirearmModules.CyclicBolt.GameClass, "allBarrelIndices"), GameItem.Value<int>())!;
        foreach (int id in new[] { -1, 0, int.MinValue, 5, -1 }) ids.Add(id);
        check("set of numbers, negative ones too", ids.Order().SequenceEqual([int.MinValue, -1, 0, 5]));

        // Through the wrappers: the game's own array on the vendo, changed and put back.
        Footlong.SharedUI.GetHitToUISpace screen = os._shootUIHandler!;
        GameArray<UnityEngine.Canvas?> canvases = screen._canvases!;
        int before = canvases.Length;
        screen._canvases = canvases.Resized(before + 1);
        check($"array of {before} canvases, one longer", screen._canvases!.Length == before + 1 && screen._canvases[before] == null
            && canvases.Zip(screen._canvases).All(p => p.First == p.Second) && canvases.All(c => c!.Class.Name == "Canvas"));
        screen._canvases = canvases;
        check("array put back", screen._canvases == canvases);

        GameArray<Vector3> made = GameArray.Of<Vector3>(Il2CppClass.Find("UnityEngine", "Vector3"), [new Vector3(1, 2, 3), new Vector3(4, 5, 6)]);
        check("new array", made.Length == 2 && made[1].z == 6 && made.Class.Name == "Vector3[]");
        bool refused = false;
        try { GameArray.Of<int>(Il2CppClass.Find("UnityEngine", "Vector3"), [1]); }
        catch (ArgumentException) { refused = true; }
        check("new array of the wrong size", refused);
        check("text array", GameArray.Strings(["a", "b"]).SequenceEqual(["a", "b"]));
    }
}
