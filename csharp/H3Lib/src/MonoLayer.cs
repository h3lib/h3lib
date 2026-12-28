using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Api = H3Lib.Il2Cpp.Api;

namespace H3Lib;

// The same functions as il2cpp's, for a build of the game that runs on Unity's Mono, such as RETUBED on PC. Everything above
// Il2Cpp.Api works with either. Most have a twin of the same name; here are the ones that differ.
static unsafe class MonoLayer
{
    // Whether the game runs on Mono.
    public static bool Active { get; private set; }

    static nint domain;
    static delegate* unmanaged<nint, nint, nint> objectNew, typeGetObject, classVtable;
    static delegate* unmanaged<nint, char*, int, nint> stringNew;
    static delegate* unmanaged<nint, nint, nuint, nint> arrayNew;
    static delegate* unmanaged<nint, nint, void*, void> staticGet;
    static delegate* unmanaged<nint, nint, void*, void> staticSet;
    static delegate* unmanaged<nint, void> classInit;
    static delegate* unmanaged<nint, nint> fieldParent, signature, returnType;
    static delegate* unmanaged<nint, uint> paramCount;
    static delegate* unmanaged<nint, nint*, nint> parameters;
    static delegate* unmanaged<nint, byte**, void> paramNames;
    static delegate* unmanaged<nint, byte*, nint> fieldFromName;
    static delegate* unmanaged<nint, byte*> typeName;
    static delegate* unmanaged<void*, void> free;
    static delegate* unmanaged<nint, int, nint> handleNew, handleWeak;
    static delegate* unmanaged<nint, nint*, nint> toText;
    static delegate* unmanaged<nint, int, int> tableRows;
    static delegate* unmanaged<nint, uint, nint> classGet;
    static delegate* unmanaged<nint, delegate* unmanaged<nint, nint, void>, nint, void> eachAssembly;

    static readonly ConcurrentDictionary<nint, nint> names = new(), argumentNames = new();
    static readonly List<nint> found = [];
    static nint* assemblies;
    static int assemblyRoom;

    // The game's Mono, or 0.
    public static nint Find()
    {
        if (!OperatingSystem.IsWindows()) return 0;
        nint lib = Library("mono-2.0-bdwgc.dll");
        Active = lib != 0;
        return lib;
    }

    // One that the game has loaded, or 0.
    public static nint Library(string name)
    {
        fixed (char* n = name) return GetModuleHandleW(n);
    }

    [DllImport("kernel32")]
    static extern nint GetModuleHandleW(char* name);

    // The function for one of il2cpp's; 0 if there is none.
    public static nint Get(nint lib, string name)
    {
        nint M(string n) => NativeLibrary.TryGetExport(lib, "mono_" + n, out nint p) ? p : 0;
        switch (name)
        {
            case "domain_get": return M("get_root_domain");
            case "domain_get_assemblies":
                eachAssembly = (delegate* unmanaged<nint, delegate* unmanaged<nint, nint, void>, nint, void>)M("domain_assembly_foreach");
                domain = ((delegate* unmanaged<nint>)M("get_root_domain"))();
                return eachAssembly == null ? 0 : (nint)(delegate* unmanaged<nint, nuint*, nint*>)&Assemblies;
            case "object_new": objectNew = (delegate* unmanaged<nint, nint, nint>)M(name); return (nint)(delegate* unmanaged<nint, nint>)&New;
            case "type_get_object": typeGetObject = (delegate* unmanaged<nint, nint, nint>)M(name); return (nint)(delegate* unmanaged<nint, nint>)&TypeObject;
            case "string_new_utf16": stringNew = (delegate* unmanaged<nint, char*, int, nint>)M(name); return (nint)(delegate* unmanaged<char*, int, nint>)&NewString;
            case "array_new": arrayNew = (delegate* unmanaged<nint, nint, nuint, nint>)M(name); return (nint)(delegate* unmanaged<nint, nuint, nint>)&NewArray;
            case "field_static_get_value":
                classVtable = (delegate* unmanaged<nint, nint, nint>)M("class_vtable");
                classInit = (delegate* unmanaged<nint, void>)M("runtime_class_init");
                fieldParent = (delegate* unmanaged<nint, nint>)M("field_get_parent");
                staticGet = (delegate* unmanaged<nint, nint, void*, void>)M(name);
                return (nint)(delegate* unmanaged<nint, void*, void>)&GetStatic;
            case "field_static_set_value": staticSet = (delegate* unmanaged<nint, nint, void*, void>)M(name); return (nint)(delegate* unmanaged<nint, void*, void>)&SetStatic;
            case "class_get_field_from_name": fieldFromName = (delegate* unmanaged<nint, byte*, nint>)M(name); return (nint)(delegate* unmanaged<nint, byte*, nint>)&Field;
            case "gchandle_new": handleNew = (delegate* unmanaged<nint, int, nint>)M("gchandle_new_v2"); return (nint)(delegate* unmanaged<nint, byte, nint>)&Handle;
            case "gchandle_new_weakref": handleWeak = (delegate* unmanaged<nint, int, nint>)M("gchandle_new_weakref_v2"); return (nint)(delegate* unmanaged<nint, byte, nint>)&Weak;
            case "gchandle_free": case "gchandle_get_target": return M(name + "_v2");
            case "method_get_param_count":
                signature = (delegate* unmanaged<nint, nint>)M("method_signature");
                paramCount = (delegate* unmanaged<nint, uint>)M("signature_get_param_count");
                return (nint)(delegate* unmanaged<nint, uint>)&ParamCount;
            case "method_get_param": parameters = (delegate* unmanaged<nint, nint*, nint>)M("signature_get_params"); return (nint)(delegate* unmanaged<nint, uint, nint>)&Param;
            case "method_get_param_name": paramNames = (delegate* unmanaged<nint, byte**, void>)M("method_get_param_names"); return (nint)(delegate* unmanaged<nint, uint, byte*>)&ParamName;
            case "method_get_return_type": returnType = (delegate* unmanaged<nint, nint>)M("signature_get_return_type"); return (nint)(delegate* unmanaged<nint, nint>)&ReturnType;
            case "method_is_generic": return NativeLibrary.TryGetExport(lib, "unity_mono_method_is_generic", out nint generic) ? generic : 0;
            case "type_get_name":
                typeName = (delegate* unmanaged<nint, byte*>)M(name);
                free = (delegate* unmanaged<void*, void>)M("free");
                return (nint)(delegate* unmanaged<nint, byte*>)&TypeName;
            case "format_exception": toText = (delegate* unmanaged<nint, nint*, nint>)M("object_to_string"); return (nint)(delegate* unmanaged<nint, byte*, int, void>)&Format;
            case "image_get_class_count": tableRows = (delegate* unmanaged<nint, int, int>)M("image_get_table_rows"); return (nint)(delegate* unmanaged<nint, nuint>)&ClassCount;
            case "image_get_class": classGet = (delegate* unmanaged<nint, uint, nint>)M("class_get"); return (nint)(delegate* unmanaged<nint, nuint, nint>)&ClassAt;
            case "class_is_interface": return M("unity_class_is_interface");
            case "class_for_each": return M("unity_class_for_each");
            case "class_get_declaring_type": return M("class_get_nesting_type");
            case "class_from_type": return M("class_from_mono_type");
            default: return M(name);
        }
    }

    [UnmanagedCallersOnly] static nint New(nint k) => objectNew(domain, k);
    [UnmanagedCallersOnly] static nint TypeObject(nint type) => typeGetObject(domain, type);
    [UnmanagedCallersOnly] static nint NewString(char* c, int n) => stringNew(domain, c, n);
    [UnmanagedCallersOnly] static nint NewArray(nint k, nuint n) => arrayNew(domain, k, n);
    [UnmanagedCallersOnly] static nint Handle(nint o, byte pinned) => handleNew(o, pinned);
    [UnmanagedCallersOnly] static nint Weak(nint o, byte track) => handleWeak(o, track);
    [UnmanagedCallersOnly] static uint ParamCount(nint m) => paramCount(signature(m));
    [UnmanagedCallersOnly] static nint ReturnType(nint m) => returnType(signature(m));
    [UnmanagedCallersOnly] static nuint ClassCount(nint image) => (nuint)tableRows(image, 2);
    [UnmanagedCallersOnly] static nint ClassAt(nint image, nuint i) => classGet(image, 0x02000001 + (uint)i);
    [UnmanagedCallersOnly] static void GetStatic(nint field, void* value) => staticGet(Table(field), field, value);
    [UnmanagedCallersOnly] static void SetStatic(nint field, void* value) => staticSet(Table(field), field, value);

    // Static fields have their values once the class's static constructor has run.
    static nint Table(nint field)
    {
        nint table = classVtable(domain, fieldParent(field));
        classInit(table);
        return table;
    }

    [UnmanagedCallersOnly]
    static nint Param(nint method, uint index)
    {
        nint s = signature(method), iter = 0, type = 0;
        for (uint i = 0; i <= index; i++)
            if ((type = parameters(s, &iter)) == 0) return 0;
        return type;
    }

    [UnmanagedCallersOnly]
    static byte* ParamName(nint method, uint index)
    {
        uint n = paramCount(signature(method));
        if (index >= n) return null;
        return ((byte**)argumentNames.GetOrAdd(method, m =>
        {
            byte** list = (byte**)NativeMemory.AllocZeroed(n, (nuint)sizeof(byte*));
            paramNames(m, list);
            return (nint)list;
        }))[index];
    }

    // RETUBED's code was recovered from the Quest game, and the field behind an event got another name.
    [UnmanagedCallersOnly]
    static nint Field(nint k, byte* name)
    {
        nint f = fieldFromName(k, name);
        if (f != 0) return f;
        fixed (byte* other = Encoding.UTF8.GetBytes("m_" + Native.FromUtf8(name) + "\0")) return fieldFromName(k, other);
    }

    // il2cpp writes List<A, B> and Outer.Inner where Mono writes List`2<A, B> and Outer/Inner.
    [UnmanagedCallersOnly]
    static byte* TypeName(nint type) => (byte*)names.GetOrAdd(type, t =>
    {
        byte* raw = typeName(t);
        string name = Native.FromUtf8(raw) ?? "";
        free(raw);
        var text = new StringBuilder(name.Length);
        for (int i = 0; i < name.Length; i++)
        {
            if (name[i] == '`') while (i + 1 < name.Length && char.IsAsciiDigit(name[i + 1])) i++;
            else text.Append(name[i] is '/' or '+' ? '.' : name[i]);
        }
        return (nint)Native.Leak(text.ToString());
    });

    [UnmanagedCallersOnly]
    static void Format(nint exception, byte* buffer, int size)
    {
        nint failed = 0, text = toText(exception, &failed);
        byte[] bytes = Encoding.UTF8.GetBytes(failed != 0 || text == 0 ? "(no message)" : Il2Cpp.ToManaged(text)!);
        int n = Math.Min(bytes.Length, size - 1);
        bytes.AsSpan(0, n).CopyTo(new Span<byte>(buffer, size));
        buffer[n] = 0;
    }

    [UnmanagedCallersOnly]
    static void Collect(nint assembly, nint context) => found.Add(assembly);

    // The list stays good until the next call, which is all that Il2CppClass.TryFind needs. Main thread or not, one at a time.
    [UnmanagedCallersOnly]
    static nint* Assemblies(nint d, nuint* count)
    {
        lock (found)
        {
            found.Clear();
            eachAssembly(d, &Collect, 0);
            if (found.Count > assemblyRoom)
            {
                assemblyRoom = found.Count + 64;   // the old one isn't freed: another thread may be reading it
                assemblies = (nint*)NativeMemory.Alloc((nuint)assemblyRoom, (nuint)sizeof(nint));
            }
            for (int i = 0; i < found.Count; i++) assemblies[i] = found[i];
            *count = (nuint)found.Count;
            return assemblies;
        }
    }
}
