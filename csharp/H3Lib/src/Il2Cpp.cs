using System;
using System.Collections.Generic;
using System.Text;

namespace H3Lib;

// The game's il2cpp runtime, through the C API libil2cpp.so exports (found with dlsym).
// ModHost calls Init before the mod's OnLoad; everything else here needs it to have succeeded.
//
// Pointers to game objects (nint) are not seen by the game's garbage collector: like a raw pointer
// in C++, one kept across frames can be freed under you. The game's own scripts (MonoBehaviours, such as Player or
// FirearmBase) stay as long as they are in the scene. For anything else, also a GameObject or Transform,
// hold a GcHandle or ask for it again.
public static unsafe class Il2Cpp
{
    internal static class Api
    {
        public static delegate* unmanaged<nint> domain_get;
        public static delegate* unmanaged<nint> thread_current;
        public static delegate* unmanaged<nint, nint> thread_attach;
        public static delegate* unmanaged<nint, void> thread_detach;
        public static delegate* unmanaged<int, void> gc_collect;
        public static delegate* unmanaged<nint, nuint*, nint*> domain_get_assemblies;
        public static delegate* unmanaged<nint, nint> assembly_get_image;
        public static delegate* unmanaged<nint, byte*, byte*, nint> class_from_name;
        public static delegate* unmanaged<nint, nint*, nint> class_get_methods;
        public static delegate* unmanaged<nint, byte*> class_get_name;
        public static delegate* unmanaged<nint, byte*> class_get_namespace;
        public static delegate* unmanaged<nint, nint> class_get_type;
        public static delegate* unmanaged<nint, nint> class_get_parent;
        public static delegate* unmanaged<nint, byte*, nint> class_get_field_from_name;
        public static delegate* unmanaged<nint, byte*> method_get_name;
        public static delegate* unmanaged<nint, uint> method_get_param_count;
        public static delegate* unmanaged<nint, uint, nint> method_get_param;
        public static delegate* unmanaged<nint, bool> method_is_generic;
        public static delegate* unmanaged<nint, nint> method_get_class;
        public static delegate* unmanaged<nint, byte*> type_get_name;
        public static delegate* unmanaged<nint, nint> type_get_object;
        public static delegate* unmanaged<nint, nint> object_new;
        public static delegate* unmanaged<nint, nint> object_get_class;
        public static delegate* unmanaged<nint, void*> object_unbox;
        public static delegate* unmanaged<nint, nint, void**, nint*, nint> runtime_invoke;
        public static delegate* unmanaged<nint, byte*, int, void> format_exception;
        public static delegate* unmanaged<char*, int, nint> string_new_utf16;
        public static delegate* unmanaged<nint, int> string_length;
        public static delegate* unmanaged<nint, char*> string_chars;
        public static delegate* unmanaged<nint, nuint, nint> array_new;
        public static delegate* unmanaged<nint, nint> class_get_element_class;
        public static delegate* unmanaged<nint, nint, void*, void> field_get_value;
        public static delegate* unmanaged<nint, nint, void*, void> field_set_value;
        public static delegate* unmanaged<nint, nuint> field_get_offset;
        // Unity 6: a handle is a pointer (Il2CppGCHandle), not the 32-bit number older versions had.
        public static delegate* unmanaged<nint, bool, nint> gchandle_new;
        public static delegate* unmanaged<nint, bool, nint> gchandle_new_weakref;
        public static delegate* unmanaged<nint, nint*, nint, void> gc_wbarrier_set_field;
        public static delegate* unmanaged<nint, void> gchandle_free;
        public static delegate* unmanaged<nint, nint> gchandle_get_target;
        public static delegate* unmanaged<nint, nint, nint> object_get_virtual_method;
        public static delegate* unmanaged<nint, void*, void> field_static_get_value;
        public static delegate* unmanaged<nint, void*, void> field_static_set_value;

        // Reflection, for the metadata dumper and debugging.
        public static delegate* unmanaged<nint, nuint> image_get_class_count;
        public static delegate* unmanaged<nint, nuint, nint> image_get_class;
        public static delegate* unmanaged<nint, byte*> image_get_name;
        public static delegate* unmanaged<nint, nint*, nint> class_get_fields;
        public static delegate* unmanaged<nint, nint*, nint> class_get_properties;
        public static delegate* unmanaged<nint, int> class_get_flags;
        public static delegate* unmanaged<nint, uint*, int> class_value_size;
        public static delegate* unmanaged<nint, bool> class_is_valuetype;
        public static delegate* unmanaged<nint, bool> class_is_enum;
        public static delegate* unmanaged<nint, bool> class_is_interface;
        public static delegate* unmanaged<nint, bool> class_is_generic;
        public static delegate* unmanaged<nint, nint> class_get_declaring_type;
        public static delegate* unmanaged<nint, nint*, nint> class_get_nested_types;
        public static delegate* unmanaged<nint, nint> class_enum_basetype;
        public static delegate* unmanaged<nint, nint> class_from_type;
        public static delegate* unmanaged<delegate* unmanaged<nint, nint, void>, nint, void> class_for_each;
        public static delegate* unmanaged<nint, byte*> field_get_name;
        public static delegate* unmanaged<nint, nint> field_get_type;
        public static delegate* unmanaged<nint, int> field_get_flags;
        public static delegate* unmanaged<nint, nint> method_get_return_type;
        public static delegate* unmanaged<nint, uint*, uint> method_get_flags;
        public static delegate* unmanaged<nint, uint, byte*> method_get_param_name;
        public static delegate* unmanaged<nint, int> type_get_type;
        public static delegate* unmanaged<nint, bool> type_is_byref;
        public static delegate* unmanaged<nint, byte*> property_get_name;
        public static delegate* unmanaged<nint, nint> property_get_get_method;
        public static delegate* unmanaged<nint, nint> property_get_set_method;
    }

    public static bool Ready { get; private set; }

    public static bool Init()
    {
        if (Ready) return true;
        nint lib = MonoLayer.Find();
        if (!MonoLayer.Active) lib = Native.Open("libil2cpp.so", Native.RTLD_NOW | Native.RTLD_NOLOAD);
        if (lib == 0)
        {
            Log.Error("libil2cpp.so is not loaded");
            return false;
        }

        bool ok = true;
        nint R(string name)
        {
            nint p = MonoLayer.Active ? MonoLayer.Get(lib, name) : Native.Sym(lib, "il2cpp_" + name);
            if (p == 0)
            {
                Log.Error("missing il2cpp export il2cpp_" + name);
                ok = false;
            }
            return p;
        }

        Api.domain_get = (delegate* unmanaged<nint>)R("domain_get");
        Api.domain_get_assemblies = (delegate* unmanaged<nint, nuint*, nint*>)R("domain_get_assemblies");
        Api.assembly_get_image = (delegate* unmanaged<nint, nint>)R("assembly_get_image");
        Api.class_from_name = (delegate* unmanaged<nint, byte*, byte*, nint>)R("class_from_name");
        Api.class_get_methods = (delegate* unmanaged<nint, nint*, nint>)R("class_get_methods");
        Api.class_get_name = (delegate* unmanaged<nint, byte*>)R("class_get_name");
        Api.class_get_namespace = (delegate* unmanaged<nint, byte*>)R("class_get_namespace");
        Api.class_get_type = (delegate* unmanaged<nint, nint>)R("class_get_type");
        Api.class_get_parent = (delegate* unmanaged<nint, nint>)R("class_get_parent");
        Api.class_get_field_from_name = (delegate* unmanaged<nint, byte*, nint>)R("class_get_field_from_name");
        Api.method_get_name = (delegate* unmanaged<nint, byte*>)R("method_get_name");
        Api.method_get_param_count = (delegate* unmanaged<nint, uint>)R("method_get_param_count");
        Api.method_get_param = (delegate* unmanaged<nint, uint, nint>)R("method_get_param");
        Api.method_is_generic = (delegate* unmanaged<nint, bool>)R("method_is_generic");
        Api.method_get_class = (delegate* unmanaged<nint, nint>)R("method_get_class");
        Api.type_get_name = (delegate* unmanaged<nint, byte*>)R("type_get_name");
        Api.thread_current = (delegate* unmanaged<nint>)R("thread_current");
        Api.thread_attach = (delegate* unmanaged<nint, nint>)R("thread_attach");
        Api.thread_detach = (delegate* unmanaged<nint, void>)R("thread_detach");
        Api.gc_collect = (delegate* unmanaged<int, void>)R("gc_collect");
        Api.type_get_object = (delegate* unmanaged<nint, nint>)R("type_get_object");
        Api.object_new = (delegate* unmanaged<nint, nint>)R("object_new");
        Api.object_get_class = (delegate* unmanaged<nint, nint>)R("object_get_class");
        Api.object_unbox = (delegate* unmanaged<nint, void*>)R("object_unbox");
        Api.runtime_invoke = (delegate* unmanaged<nint, nint, void**, nint*, nint>)R("runtime_invoke");
        Api.format_exception = (delegate* unmanaged<nint, byte*, int, void>)R("format_exception");
        Api.string_new_utf16 = (delegate* unmanaged<char*, int, nint>)R("string_new_utf16");
        Api.string_length = (delegate* unmanaged<nint, int>)R("string_length");
        Api.string_chars = (delegate* unmanaged<nint, char*>)R("string_chars");
        Api.class_get_element_class = (delegate* unmanaged<nint, nint>)R("class_get_element_class");
        Api.array_new = (delegate* unmanaged<nint, nuint, nint>)R("array_new");
        Api.field_get_value = (delegate* unmanaged<nint, nint, void*, void>)R("field_get_value");
        Api.field_set_value = (delegate* unmanaged<nint, nint, void*, void>)R("field_set_value");
        Api.field_get_offset = (delegate* unmanaged<nint, nuint>)R("field_get_offset");
        Api.gchandle_new = (delegate* unmanaged<nint, bool, nint>)R("gchandle_new");
        Api.gchandle_new_weakref = (delegate* unmanaged<nint, bool, nint>)R("gchandle_new_weakref");
        Api.gc_wbarrier_set_field = (delegate* unmanaged<nint, nint*, nint, void>)R("gc_wbarrier_set_field");
        Api.gchandle_free = (delegate* unmanaged<nint, void>)R("gchandle_free");
        Api.gchandle_get_target = (delegate* unmanaged<nint, nint>)R("gchandle_get_target");
        Api.object_get_virtual_method = (delegate* unmanaged<nint, nint, nint>)R("object_get_virtual_method");
        Api.field_static_get_value = (delegate* unmanaged<nint, void*, void>)R("field_static_get_value");
        Api.field_static_set_value = (delegate* unmanaged<nint, void*, void>)R("field_static_set_value");
        Api.image_get_class_count = (delegate* unmanaged<nint, nuint>)R("image_get_class_count");
        Api.image_get_class = (delegate* unmanaged<nint, nuint, nint>)R("image_get_class");
        Api.image_get_name = (delegate* unmanaged<nint, byte*>)R("image_get_name");
        Api.class_get_fields = (delegate* unmanaged<nint, nint*, nint>)R("class_get_fields");
        Api.class_get_properties = (delegate* unmanaged<nint, nint*, nint>)R("class_get_properties");
        Api.class_get_flags = (delegate* unmanaged<nint, int>)R("class_get_flags");
        Api.class_value_size = (delegate* unmanaged<nint, uint*, int>)R("class_value_size");
        Api.class_is_valuetype = (delegate* unmanaged<nint, bool>)R("class_is_valuetype");
        Api.class_is_enum = (delegate* unmanaged<nint, bool>)R("class_is_enum");
        Api.class_is_interface = (delegate* unmanaged<nint, bool>)R("class_is_interface");
        Api.class_is_generic = (delegate* unmanaged<nint, bool>)R("class_is_generic");
        Api.class_get_declaring_type = (delegate* unmanaged<nint, nint>)R("class_get_declaring_type");
        Api.class_get_nested_types = (delegate* unmanaged<nint, nint*, nint>)R("class_get_nested_types");
        Api.class_enum_basetype = (delegate* unmanaged<nint, nint>)R("class_enum_basetype");
        Api.class_from_type = (delegate* unmanaged<nint, nint>)R("class_from_type");
        Api.class_for_each = (delegate* unmanaged<delegate* unmanaged<nint, nint, void>, nint, void>)R("class_for_each");
        Api.field_get_name = (delegate* unmanaged<nint, byte*>)R("field_get_name");
        Api.field_get_type = (delegate* unmanaged<nint, nint>)R("field_get_type");
        Api.field_get_flags = (delegate* unmanaged<nint, int>)R("field_get_flags");
        Api.method_get_return_type = (delegate* unmanaged<nint, nint>)R("method_get_return_type");
        Api.method_get_flags = (delegate* unmanaged<nint, uint*, uint>)R("method_get_flags");
        Api.method_get_param_name = (delegate* unmanaged<nint, uint, byte*>)R("method_get_param_name");
        Api.type_get_type = (delegate* unmanaged<nint, int>)R("type_get_type");
        Api.type_is_byref = (delegate* unmanaged<nint, bool>)R("type_is_byref");
        Api.property_get_name = (delegate* unmanaged<nint, byte*>)R("property_get_name");
        Api.property_get_get_method = (delegate* unmanaged<nint, nint>)R("property_get_get_method");
        Api.property_get_set_method = (delegate* unmanaged<nint, nint>)R("property_get_set_method");
        Ready = ok;
        return ok;
    }

    // Runs it with this thread known to the game. The game's garbage collector doesn't know a thread that
    // the loader or C# made, and were it to start on such a one, it would abort the game.
    internal static void WithThread(Action run)
    {
        nint attached = Api.thread_current() == 0 ? Api.thread_attach(Api.domain_get()) : 0;
        try
        {
            run();
        }
        finally
        {
            if (attached != 0) Api.thread_detach(attached);
        }
    }

    // --- strings ---------------------------------------------------------------------------

    // New game (System.String) string.
    public static nint String(string s)
    {
        fixed (char* c = s) return Api.string_new_utf16(c, s.Length);
    }

    // C# copy of a game string; null for a null pointer.
    public static string? ToManaged(nint il2cppString)
    {
        if (il2cppString == 0) return null;
        return new string(Api.string_chars(il2cppString), 0, Api.string_length(il2cppString));
    }

    // --- objects ---------------------------------------------------------------------------

    public static Il2CppClass ClassOf(nint obj) => new(Api.object_get_class(obj));

    // Pointer to a boxed value's data (the object pointer itself is the box header).
    public static void* Unbox(nint boxed) => Api.object_unbox(boxed);

    public static T Unbox<T>(nint boxed) where T : unmanaged => *(T*)Api.object_unbox(boxed);

    // Game array data starts 32 bytes in (klass, monitor, bounds, length on 64-bit).
    public static T* ArrayData<T>(nint array) where T : unmanaged => (T*)(array + 32);

    public static long ArrayLength(nint array) => *(long*)(array + 24);

    // Stores an object in a game array of objects. Don't write to ArrayData<nint> yourself: the game's
    // garbage collector has to be told.
    public static void SetArrayItem(nint array, int index, nint item) =>
        Api.gc_wbarrier_set_field(array, ArrayData<nint>(array) + index, item);

    // New game string[], as a pointer. GameArray.Strings gives a typed one.
    public static nint StringArray(IReadOnlyList<string> strings)
    {
        nint array = Api.array_new(Il2CppClass.Find("System", "String").Ptr, (nuint)strings.Count);
        for (int i = 0; i < strings.Count; i++) SetArrayItem(array, i, String(strings[i]));
        return array;
    }

    internal static string? Str(byte* p) => Native.FromUtf8(p);

    internal static string FormatException(nint exc)
    {
        byte* buf = stackalloc byte[2048];
        buf[0] = 0;
        Api.format_exception(exc, buf, 2047);
        buf[2047] = 0;   // a long text comes without its end
        return Str(buf) ?? "(no message)";
    }
}

// An exception thrown by game code called through Il2CppMethod.Invoke.
public sealed class Il2CppException(string message, nint exception) : Exception(message)
{
    public nint GameException { get; } = exception;
}
