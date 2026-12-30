using System.Collections.Generic;
using H3Game.Footlong.Content;

namespace H3Lib;

// Everything the game defines as content, by kind: ItemDef, SosigProfile, SceneDef, GameModeDef, ...
//
//   foreach (SceneDef scene in GameContent.All<SceneDef>()) Log.Info(scene.Name!);
//
// Goes through all of it, so keep the result instead of asking every frame. On Unity's thread only.
public static class GameContent
{
    public static List<T> All<T>() where T : ReferencableAsset, IWrapper<T>
    {
        var found = new List<T>();
        var all = ContentLoadManager.ReferencableAssetsByExtRef;
        if (all == null) return found;
        foreach (ReferencableAsset? asset in all.Values)
            if (As<T>(asset) is { } a) found.Add(a);
        return found;
    }

    static T? As<T>(ReferencableAsset? asset) where T : ReferencableAsset, IWrapper<T>
    {
        return asset is not null && asset.Class.Is(T.GameClass) ? T.From(asset) : null;
    }

    // By id, such as extref://footlong.base/SceneDef_Hub. Null if there is none, or if it is another kind.
    public static T? Find<T>(string id) where T : ReferencableAsset, IWrapper<T> =>
        ContentLoadManager.ReferencableAssetsByExtRef is { } all && all.TryGetValue(id, out ReferencableAsset? asset) ? As<T>(asset) : null;

    static readonly Dictionary<string, nint> loaded = [];

    // What an InternalReference points at. The game keeps models and pictures that way, and wrappers show it as a nint:
    //   GameObject? glove = GameContent.Load<GameObject>(item.GetProperty<ItemWearableDef>()!.gloveWornPrefab);
    // Waits while the game loads it, and it stays loaded until the game closes. Null for an empty one or another kind.
    public static T? Load<T>(nint internalReference) where T : H3Game.UnityEngine.Object, IWrapper<T>
    {
        if (internalReference == 0) return null;
        var reference = new InternalReference(internalReference);
        if (string.IsNullOrEmpty(reference.AssetGuid)) return null;
        string id = $"{reference.AssetGuid}/{reference.SubAssetName}/{reference.SubAssetType}";
        if (!loaded.TryGetValue(id, out nint asset))
        {
            // The handle is what keeps it loaded.
            nint handle = GcHandle.KeepForever(reference.GetHandle("H3Lib", "", 0));
            asset = handle == 0 ? 0 : GcHandle.KeepForever(Il2Cpp.ClassOf(handle).Method("get_Object").Invoke(handle));
            if (asset == 0) return null;
            loaded[id] = asset;
        }
        return Il2Cpp.ClassOf(asset).Is(T.GameClass) ? T.From(asset) : null;
    }
}
