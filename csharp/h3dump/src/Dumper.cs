using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Runtime.InteropServices;
using H3Lib;

namespace H3Dump;

// Writes every class of every loaded assembly (except the .NET base library) with its fields,
// methods, parameter and return types, properties and enum values to <ModData>/h3dump.json.
// tools/gen_wrappers.py turns that into H3Lib's generated wrappers.
//
// Format: "game" is its version, then one object per class:
//   { "asm", "ns", "name", "declaring", "parent", "kind": class|struct|enum|interface,
//     "abstract", "sealed", "generic", "enumBase", "size", "align" (structs, without object header),
//     "fields": [{ "name", "type", "static", "literal", "value", "offset" }],
//     "methods": [{ "name", "ret", "params": [{ "name", "type" }], "static", "virtual", "abstract",
//                   "generic", "code" }],
//     "properties": [{ "name", "get", "set" }] }
// A type is { "name": il2cpp type name, "kind": IL2CPP_TYPE_* number, "class": full class name,
// "byref" }.
public sealed unsafe class Dumper : Mod
{
    const int FieldStatic = 0x10, FieldLiteral = 0x40;
    const uint MethodStatic = 0x10, MethodVirtual = 0x40, MethodAbstract = 0x400;
    const int TypeAbstract = 0x80, TypeSealed = 0x100;

    // h3dump.cfg "trace=1": log each class before reading it, to find one that aborts il2cpp.
    static bool Trace;

    static delegate* unmanaged<nint, nint, void> origUpdate;
    static bool done;

    [DllImport("libc.so")]
    static extern int gettid();

    // load() runs on a thread il2cpp's GC doesn't know: reading every class allocates enough to start
    // a collection, which aborts there ("Collecting from unknown thread"). So only hook here, and dump
    // the first time the main menu's Update runs, on Unity's thread.
    protected override void OnLoad()
    {
        Log.Info($"load on thread {gettid()}");
        Il2CppMethod update = Il2CppClass.Find("Footlong", "MainMenuController").Method("Update");
        Hook.Install(update, (delegate* unmanaged<nint, nint, void>)&UpdateHook, o => origUpdate = (delegate* unmanaged<nint, nint, void>)o);
        Log.Info("waiting for MainMenuController.Update");
    }

    [UnmanagedCallersOnly]
    static void UpdateHook(nint self, nint method)
    {
        if (!done)
        {
            done = true;
            try
            {
                Log.Info($"dumping on thread {gettid()}");
                Dump();
            }
            catch (Exception e)
            {
                Log.Error("dump failed", e);
            }
        }
        origUpdate(self, method);
    }

    static void Dump()
    {
        Trace = Config.Load(ModData.Combine("h3dump.cfg")).GetBool("trace", false);
        var sw = Stopwatch.StartNew();
        string path = ModData.Combine("h3dump.json");
        int classes = 0;
        using (var stream = File.Create(path))
        using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false }))
        {
            w.WriteStartObject();
            w.WriteString("h3lib", H3LibInfo.Version);
            w.WriteString("game", H3LibInfo.Game);
            w.WriteStartArray("classes");
            nuint count = 0;
            nint* assemblies = Il2Cpp.Api.domain_get_assemblies(Il2Cpp.Api.domain_get(), &count);
            for (nuint a = 0; a < count; a++)
            {
                nint image = Il2Cpp.Api.assembly_get_image(assemblies[a]);
                string asm = Str(Il2Cpp.Api.image_get_name(image));
                if (asm == "mscorlib.dll" || asm.StartsWith("System", StringComparison.Ordinal) || asm.StartsWith("Mono.", StringComparison.Ordinal))
                    continue;
                nuint n = Il2Cpp.Api.image_get_class_count(image);
                for (nuint i = 0; i < n; i++)
                {
                    nint k = Il2Cpp.Api.image_get_class(image, i);
                    if (k == 0) continue;
                    if (Trace) Log.Info($"class {asm} {i}/{n} {FullName(k)}");
                    try
                    {
                        WriteClass(w, asm, k);
                        classes++;
                    }
                    catch (Exception e)
                    {
                        Log.Error($"class {FullName(k)}", e);
                    }
                }
                w.Flush();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        Log.Info($"wrote {classes} classes to {path} in {sw.ElapsedMilliseconds} ms ({new FileInfo(path).Length} bytes)");
    }

    static string Str(byte* p) => Il2Cpp.Str(p) ?? "";

    static string FullName(nint k)
    {
        if (k == 0) return "";
        nint decl = Il2Cpp.Api.class_get_declaring_type(k);
        string name = Str(Il2Cpp.Api.class_get_name(k));
        if (decl != 0) return FullName(decl) + "/" + name;
        string ns = Str(Il2Cpp.Api.class_get_namespace(k));
        return ns.Length == 0 ? name : ns + "." + name;
    }

    static void WriteType(Utf8JsonWriter w, string prop, nint type)
    {
        w.WriteStartObject(prop);
        if (type != 0)
        {
            w.WriteString("name", Str(Il2Cpp.Api.type_get_name(type)));
            w.WriteNumber("kind", Il2Cpp.Api.type_get_type(type));
            // class_from_type aborts il2cpp for some kinds: by-ref (OVRCompositionUtil.SafeDestroy(ref
            // GameObject)) and pointers (AssemblyTypeRegistry.Equals(void*, void*, int)). The generator
            // needs the class only for classes, structs/enums and generic instances, so ask only then.
            int kind = Il2Cpp.Api.type_get_type(type);
            if (Il2Cpp.Api.type_is_byref(type))
            {
                w.WriteBoolean("byref", true);
            }
            else if (kind == 0x11 || kind == 0x12 || kind == 0x15)
            {
                nint k = Il2Cpp.Api.class_from_type(type);
                if (k != 0) w.WriteString("class", FullName(k));
            }
        }
        w.WriteEndObject();
    }

    static void WriteClass(Utf8JsonWriter w, string asm, nint k)
    {
        w.WriteStartObject();
        w.WriteString("asm", asm);
        w.WriteString("ns", Str(Il2Cpp.Api.class_get_namespace(k)));
        w.WriteString("name", Str(Il2Cpp.Api.class_get_name(k)));
        nint decl = Il2Cpp.Api.class_get_declaring_type(k);
        if (decl != 0) w.WriteString("declaring", FullName(decl));
        nint parent = Il2Cpp.Api.class_get_parent(k);
        if (parent != 0) w.WriteString("parent", FullName(parent));

        bool isEnum = Il2Cpp.Api.class_is_enum(k);
        string kind = Il2Cpp.Api.class_is_interface(k) ? "interface"
            : isEnum ? "enum"
            : Il2Cpp.Api.class_is_valuetype(k) ? "struct"
            : "class";
        w.WriteString("kind", kind);
        int flags = Il2Cpp.Api.class_get_flags(k);
        if ((flags & TypeAbstract) != 0) w.WriteBoolean("abstract", true);
        if ((flags & TypeSealed) != 0) w.WriteBoolean("sealed", true);
        if (Il2Cpp.Api.class_is_generic(k)) w.WriteBoolean("generic", true);
        if (isEnum)
        {
            nint b = Il2Cpp.Api.class_enum_basetype(k);
            if (b != 0) w.WriteString("enumBase", Str(Il2Cpp.Api.type_get_name(b)));
        }

        if (Trace) Log.Info("  fields");
        w.WriteStartArray("fields");
        nint iter = 0, f;
        while ((f = Il2Cpp.Api.class_get_fields(k, &iter)) != 0)
        {
            if (Trace) Log.Info($"  field {Str(Il2Cpp.Api.field_get_name(f))}");
            int ff = Il2Cpp.Api.field_get_flags(f);
            nint t = Il2Cpp.Api.field_get_type(f);
            w.WriteStartObject();
            w.WriteString("name", Str(Il2Cpp.Api.field_get_name(f)));
            WriteType(w, "type", t);
            if ((ff & FieldStatic) != 0) w.WriteBoolean("static", true);
            if ((ff & FieldLiteral) != 0)
            {
                w.WriteBoolean("literal", true);
                // Enum and primitive constants: read the value (8 bytes covers every integer type).
                int tk = t == 0 ? 0 : Il2Cpp.Api.type_get_type(t);
                if (isEnum || (tk >= 2 && tk <= 0xb))
                {
                    long v = 0;
                    Il2Cpp.Api.field_static_get_value(f, &v);
                    w.WriteNumber("value", v);
                }
            }
            else if ((ff & FieldStatic) == 0)
            {
                w.WriteNumber("offset", (long)Il2Cpp.Api.field_get_offset(f));
            }
            w.WriteEndObject();
        }
        w.WriteEndArray();
        // After the fields: reading them makes il2cpp lay the struct out.
        if (kind == "struct" && !Il2Cpp.Api.class_is_generic(k))
        {
            uint align = 0;
            w.WriteNumber("size", Il2Cpp.Api.class_value_size(k, &align));
            w.WriteNumber("align", align);
        }

        w.WriteStartArray("methods");
        iter = 0;
        nint m;
        while ((m = Il2Cpp.Api.class_get_methods(k, &iter)) != 0)
        {
            if (Trace) Log.Info($"  method {Str(Il2Cpp.Api.method_get_name(m))}");
            uint iflags = 0;
            uint mf = Il2Cpp.Api.method_get_flags(m, &iflags);
            w.WriteStartObject();
            w.WriteString("name", Str(Il2Cpp.Api.method_get_name(m)));
            WriteType(w, "ret", Il2Cpp.Api.method_get_return_type(m));
            w.WriteStartArray("params");
            uint pc = Il2Cpp.Api.method_get_param_count(m);
            for (uint i = 0; i < pc; i++)
            {
                w.WriteStartObject();
                w.WriteString("name", Str(Il2Cpp.Api.method_get_param_name(m, i)));
                WriteType(w, "type", Il2Cpp.Api.method_get_param(m, i));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            if ((mf & MethodStatic) != 0) w.WriteBoolean("static", true);
            if ((mf & MethodVirtual) != 0) w.WriteBoolean("virtual", true);
            if ((mf & MethodAbstract) != 0) w.WriteBoolean("abstract", true);
            if (Il2Cpp.Api.method_is_generic(m)) w.WriteBoolean("generic", true);
            if (*(nint*)m != 0) w.WriteBoolean("code", true);
            w.WriteEndObject();
        }
        w.WriteEndArray();

        if (Trace) Log.Info("  properties");
        w.WriteStartArray("properties");
        iter = 0;
        nint p;
        while ((p = Il2Cpp.Api.class_get_properties(k, &iter)) != 0)
        {
            w.WriteStartObject();
            w.WriteString("name", Str(Il2Cpp.Api.property_get_name(p)));
            nint g = Il2Cpp.Api.property_get_get_method(p), s = Il2Cpp.Api.property_get_set_method(p);
            if (g != 0) w.WriteString("get", Str(Il2Cpp.Api.method_get_name(g)));
            if (s != 0) w.WriteString("set", Str(Il2Cpp.Api.method_get_name(s)));
            w.WriteEndObject();
        }
        w.WriteEndArray();

        w.WriteEndObject();
    }
}
