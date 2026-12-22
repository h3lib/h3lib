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
        Il2CppClass c = asset?.Class ?? default, wanted = T.GameClass;
        while (!c.IsNull && c != wanted) c = c.Parent;
        return c.IsNull ? null : T.From(asset!);
    }

    // By id, such as extref://footlong.base/SceneDef_Hub. Null if there is none, or if it is another kind.
    public static T? Find<T>(string id) where T : ReferencableAsset, IWrapper<T> =>
        ContentLoadManager.ReferencableAssetsByExtRef is { } all && all.TryGetValue(id, out ReferencableAsset? asset) ? As<T>(asset) : null;
}
