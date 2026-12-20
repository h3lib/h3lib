using System;

namespace H3Lib.Unity;

// Wrappers for the UnityEngine classes mods use most. Each looks its methods up the first time the
// class is used (the nested M class), so a missing method throws then, with the overloads logged.

public class UnityObject(nint ptr) : Il2CppObject(ptr)
{
    static class M
    {
        public static readonly Il2CppClass Class = Il2CppClass.Find("UnityEngine", "Object");
        public static readonly Il2CppMethod get_name = Class.Method("get_name");
        public static readonly Il2CppMethod set_name = Class.Method("set_name", "System.String");
        // The non-generic Instantiate(Object), not Instantiate<T>(T).
        public static readonly Il2CppMethod Instantiate = Class.Method("Instantiate", "UnityEngine.Object");
        public static readonly Il2CppMethod Destroy = Class.Method("Destroy", "UnityEngine.Object");
    }

    public static Il2CppClass GameClass => M.Class;
    public static UnityObject? From(nint p) => p == 0 ? null : new UnityObject(p);

    public string name
    {
        get => Il2Cpp.ToManaged(M.get_name.Call<nint>(Ptr)) ?? "";
        set => M.set_name.CallVoid(Ptr, Il2Cpp.String(value));
    }

    // Object.Instantiate(original): a copy of the object (for a component, of its whole GameObject),
    // returned as the same kind of object. Wrap it: Vendo.From(Instantiate(vendo)).
    public static nint Instantiate(nint original) => M.Instantiate.CallStatic<nint, nint>(original);

    // Object.Destroy: destroyed at the end of the frame.
    public static void Destroy(nint obj) => M.Destroy.CallStaticVoid(obj);
}

public class GameObject(nint ptr) : UnityObject(ptr)
{
    static class M
    {
        public static readonly Il2CppClass Class = Il2CppClass.Find("UnityEngine", "GameObject");
        public static readonly Il2CppMethod get_transform = Class.Method("get_transform");
        public static readonly Il2CppMethod get_activeSelf = Class.Method("get_activeSelf");
        public static readonly Il2CppMethod SetActive = Class.Method("SetActive", "System.Boolean");
        public static readonly Il2CppMethod GetComponent = Class.Method("GetComponent", "System.Type");
        public static readonly Il2CppMethod GetComponentInChildren = Class.Method("GetComponentInChildren", "System.Type", "System.Boolean");
    }

    public static new Il2CppClass GameClass => M.Class;
    public static new GameObject? From(nint p) => p == 0 ? null : new GameObject(p);

    public Transform transform => new(M.get_transform.Call<nint>(Ptr));
    public bool activeSelf => M.get_activeSelf.Call<bool>(Ptr);
    public void SetActive(bool value) => M.SetActive.CallVoid(Ptr, value);

    // A component of that game class on this object, or 0.
    public nint GetComponent(Il2CppClass type) => M.GetComponent.Call<nint, nint>(Ptr, type.TypeObject);
    public nint GetComponentInChildren(Il2CppClass type, bool includeInactive = false) =>
        M.GetComponentInChildren.Call<nint, bool, nint>(Ptr, type.TypeObject, includeInactive);
}

public class Component(nint ptr) : UnityObject(ptr)
{
    static class M
    {
        public static readonly Il2CppClass Class = Il2CppClass.Find("UnityEngine", "Component");
        public static readonly Il2CppMethod get_transform = Class.Method("get_transform");
        public static readonly Il2CppMethod get_gameObject = Class.Method("get_gameObject");
        public static readonly Il2CppMethod GetComponent = Class.Method("GetComponent", "System.Type");
        public static readonly Il2CppMethod GetComponentInChildren = Class.Method("GetComponentInChildren", "System.Type", "System.Boolean");
    }

    public static new Il2CppClass GameClass => M.Class;
    public static new Component? From(nint p) => p == 0 ? null : new Component(p);

    public Transform transform => new(M.get_transform.Call<nint>(Ptr));
    public GameObject gameObject => new(M.get_gameObject.Call<nint>(Ptr));

    public nint GetComponent(Il2CppClass type) => M.GetComponent.Call<nint, nint>(Ptr, type.TypeObject);
    public nint GetComponentInChildren(Il2CppClass type, bool includeInactive = false) =>
        M.GetComponentInChildren.Call<nint, bool, nint>(Ptr, type.TypeObject, includeInactive);
}

public class Behaviour(nint ptr) : Component(ptr)
{
    static class M
    {
        public static readonly Il2CppClass Class = Il2CppClass.Find("UnityEngine", "Behaviour");
        public static readonly Il2CppMethod get_enabled = Class.Method("get_enabled");
        public static readonly Il2CppMethod set_enabled = Class.Method("set_enabled", "System.Boolean");
    }

    public static new Il2CppClass GameClass => M.Class;
    public static new Behaviour? From(nint p) => p == 0 ? null : new Behaviour(p);

    public bool enabled
    {
        get => M.get_enabled.Call<bool>(Ptr);
        set => M.set_enabled.CallVoid(Ptr, value);
    }
}

public class MonoBehaviour(nint ptr) : Behaviour(ptr)
{
    public static new MonoBehaviour? From(nint p) => p == 0 ? null : new MonoBehaviour(p);
}

public class Transform(nint ptr) : Component(ptr)
{
    static class M
    {
        public static readonly Il2CppClass Class = Il2CppClass.Find("UnityEngine", "Transform");
        public static readonly Il2CppMethod get_position = Class.Method("get_position");
        public static readonly Il2CppMethod set_position = Class.Method("set_position", "UnityEngine.Vector3");
        public static readonly Il2CppMethod get_localPosition = Class.Method("get_localPosition");
        public static readonly Il2CppMethod set_localPosition = Class.Method("set_localPosition", "UnityEngine.Vector3");
        public static readonly Il2CppMethod get_right = Class.Method("get_right");
        public static readonly Il2CppMethod get_forward = Class.Method("get_forward");
        public static readonly Il2CppMethod get_up = Class.Method("get_up");
        public static readonly Il2CppMethod get_parent = Class.Method("get_parent");
        public static readonly Il2CppMethod SetParent = Class.Method("SetParent", "UnityEngine.Transform", "System.Boolean");
    }

    public static new Il2CppClass GameClass => M.Class;
    public static new Transform? From(nint p) => p == 0 ? null : new Transform(p);

    public Vector3 position
    {
        get => M.get_position.Call<Vector3>(Ptr);
        set => M.set_position.CallVoid(Ptr, value);
    }

    public Vector3 localPosition
    {
        get => M.get_localPosition.Call<Vector3>(Ptr);
        set => M.set_localPosition.CallVoid(Ptr, value);
    }

    public Vector3 right => M.get_right.Call<Vector3>(Ptr);
    public Vector3 forward => M.get_forward.Call<Vector3>(Ptr);
    public Vector3 up => M.get_up.Call<Vector3>(Ptr);
    public Transform? parent => From(M.get_parent.Call<nint>(Ptr));

    public void SetParent(Transform? parent, bool worldPositionStays = true) =>
        M.SetParent.CallVoid(Ptr, (nint)parent, worldPositionStays);
}
