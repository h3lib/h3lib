using System.Linq;
using H3Game.Footlong.Content;
using H3Game.UnityEngine;

namespace H3Lib;

// Unity's generic functions, which the game's code doesn't have for every type:
//
//   FirearmBase? gun = thing.GetComponent<FirearmBase>();
//   FirearmBase[] guns = GameObjects.All<FirearmBase>();
//   ItemFirearmDef? def = item.GetProperty<ItemFirearmDef>();
//
// On Unity's thread only.
public static class GameObjects
{
    // Every one in the loaded scenes. Slow, so not every frame.
    public static T[] All<T>(bool includeInactive = false) where T : Object, IWrapper<T> =>
        Object.FindObjectsOfType(T.GameClass.TypeObject, includeInactive)?.Select(o => T.From(o!)!).ToArray() ?? [];

    public static T? GetComponent<T>(this GameObject o) where T : Component, IWrapper<T> =>
        T.From(o.GetComponent(T.GameClass.TypeObject));
    public static T? GetComponent<T>(this Component c) where T : Component, IWrapper<T> =>
        T.From(c.GetComponent(T.GameClass.TypeObject));

    // Whether it is there and not destroyed. Unity's == null says that too, but ours only compares pointers.
    // For objects you have kept: a script (MonoBehaviour) can be asked as long as its scene is there. Others, and scripts after
    // that, need a GcHandle: the game uses the memory of what it cleared up again, and asking that can crash.
    public static bool IsAlive([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] this Object? o) =>
        o is not null && o.Ptr != 0 && Object.IsNativeObjectAlive(o);

    // On the object itself or the first one below it.
    public static T? GetComponentInChildren<T>(this GameObject o, bool includeInactive = false) where T : Component, IWrapper<T> =>
        T.From(o.GetComponentInChildren(T.GameClass.TypeObject, includeInactive));
    public static T? GetComponentInChildren<T>(this Component c, bool includeInactive = false) where T : Component, IWrapper<T> =>
        c.gameObject!.GetComponentInChildren<T>(includeInactive);

    // On the object itself or the nearest one above it.
    public static T? GetComponentInParent<T>(this GameObject o, bool includeInactive = false) where T : Component, IWrapper<T> =>
        T.From(o.GetComponentInParent(T.GameClass.TypeObject, includeInactive));
    public static T? GetComponentInParent<T>(this Component c, bool includeInactive = false) where T : Component, IWrapper<T> =>
        c.gameObject!.GetComponentInParent<T>(includeInactive);

    public static T AddComponent<T>(this GameObject o) where T : Component, IWrapper<T> =>
        T.From(o.AddComponent(T.GameClass.TypeObject))!;

    public static bool HasProperty<T>(this ItemDef item) where T : ItemDefProperty, IWrapper<T> =>
        item.HasProperty(T.GameClass.TypeObject);
    public static T? GetProperty<T>(this ItemDef item) where T : ItemDefProperty, IWrapper<T> =>
        item.HasProperty<T>() ? T.From(item.GetProperty(T.GameClass.TypeObject)) : null;
}
