using System;
using System.Collections.Concurrent;

namespace H3Lib;

// A field of a game class (FieldInfo*). Find with klass.Field("_vendOS").
//
// il2cpp's field_set_value takes a reference-type value as the object pointer itself but a value
// type as a pointer to the value; passing &obj for an object field crashed MODR 0.1.1-0.1.8.
// So there are two pairs here: GetObject/SetObject for fields that hold objects (classes, strings,
// arrays) and Get<T>/Set<T> for value-type fields (int, bool, float, Vector3, enums as their int).
public readonly unsafe struct Il2CppField(nint ptr)
{
    public nint Ptr { get; } = ptr;
    public bool IsNull => Ptr == 0;

    // The class of what the field holds.
    public Il2CppClass Class => new(Il2Cpp.Api.class_from_type(Il2Cpp.Api.field_get_type(Ptr)));

    public nint GetObject(nint obj)
    {
        nint v = 0;
        Il2Cpp.Api.field_get_value(obj, Ptr, &v);
        return v;
    }

    public void SetObject(nint obj, nint value) => Il2Cpp.Api.field_set_value(obj, Ptr, (void*)value);

    public T Get<T>(nint obj) where T : unmanaged
    {
        T v = default;
        if (sizeof(T) > 8) Sizes<T>.Check(this);
        Il2Cpp.Api.field_get_value(obj, Ptr, &v);
        return v;
    }

    public void Set<T>(nint obj, T value) where T : unmanaged 
    {
        if (sizeof(T) > 8) Sizes<T>.Check(this);
        Il2Cpp.Api.field_set_value(obj, Ptr, &value);
    }

    // Static fields: same split between objects and value types.
    public nint GetStaticObject()
    {
        nint v = 0;
        Il2Cpp.Api.field_static_get_value(Ptr, &v);
        return v;
    }

    public void SetStaticObject(nint value) => Il2Cpp.Api.field_static_set_value(Ptr, (void*)value);

    public T GetStatic<T>() where T : unmanaged
    {
        T v = default;
        if (sizeof(T) > 8) Sizes<T>.Check(this);
        Il2Cpp.Api.field_static_get_value(Ptr, &v);
        return v;
    }

    public void SetStatic<T>(T value) where T : unmanaged 
    {
        if (sizeof(T) > 8) Sizes<T>.Check(this);
        Il2Cpp.Api.field_static_set_value(Ptr, &value);
    }

    // A struct that has another size than ours, after a game update, would overwrite memory.
    static class Sizes<T> where T : unmanaged
    {
        static readonly ConcurrentDictionary<nint, bool> known = new();

        public static void Check(Il2CppField field)
        {
            if (known.ContainsKey(field.Ptr)) return;
            Il2CppClass type = field.Class;
            int size = Il2Cpp.Api.class_value_size(type.Ptr, null);
            if (size != sizeof(T))
                throw new InvalidOperationException($"a {type} is {size} bytes in this version of the game, not {sizeof(T)}: {typeof(T).Name}");
            known[field.Ptr] = true;
        }
    }

    // Byte offset of the field inside an instance (including the 16-byte object header).
    public nuint Offset => Il2Cpp.Api.field_get_offset(Ptr);
}
