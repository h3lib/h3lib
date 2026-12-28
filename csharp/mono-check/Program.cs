// Checks H3Lib's layer for Mono against RETUBED's game files without starting the game: .NET 10 and the game's Mono in one process,
// and every class of h3dump.json, as the Quest game has them, looked up through H3Lib. Build H3Lib first (h3lib-mod\build.ps1).
// dotnet run -c Release -- D:\RETUBED\app\recompdata\game ..\..\metadata\h3dump.json
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using H3Lib;

unsafe
{
    string game = Path.GetFullPath(args[0]), managed = game + @"\RETUBED_Data\Managed";
    nint lib = NativeLibrary.Load(game + @"\MonoBleedingEdge\EmbedRuntime\mono-2.0-bdwgc.dll");
    nint F(string n) => NativeLibrary.GetExport(lib, "mono_" + n);
    byte* U(string s) => (byte*)Marshal.StringToCoTaskMemUTF8(s);
    ((delegate* unmanaged<byte*, byte*, void>)F("set_dirs"))(U(managed), U(game + @"\MonoBleedingEdge\etc"));
    ((delegate* unmanaged<byte*, void>)F("set_assemblies_path"))(U(managed));
    nint domain = ((delegate* unmanaged<byte*, byte*, nint>)F("jit_init_version"))(U("check"), U("v4.0.30319"));
    foreach (string f in Directory.GetFiles(managed, "*.dll")) ((delegate* unmanaged<nint, byte*, nint>)F("domain_assembly_open"))(domain, U(f));

    int bad = 0;
    void Check(string what, bool ok)
    {
        Console.WriteLine($"{(ok ? "ok: " : "FAILED: ")}{what}");
        if (!ok) bad++;
    }
    var said = new List<string>();
    Log.OnPc = (_, tag, text) => said.Add(text);
    Check("H3Lib starts on Mono " + string.Join("; ", said), Il2Cpp.Init());

    // --- what mods do most ---
    nint hello = Il2Cpp.String("  höt dög  ");
    Il2CppClass str = Il2CppClass.Find("System", "String");
    Check("a string there and back", Il2Cpp.ToManaged(str.Method("Trim").Invoke(hello)) == "höt dög");
    int at = 2, far = 500;
    Check("a call with a number", Il2Cpp.ToManaged(str.Method("Substring", "System.Int32").Invoke(hello, Arg.Of(&at))) == "höt dög  ");
    try { str.Method("Substring", "System.Int32").Invoke(hello, Arg.Of(&far)); Check("an exception of the game", false); }
    catch (Il2CppException e) { Check("an exception of the game: " + e.Message.Split('\n')[0], e.Message.Contains("ArgumentOutOfRange")); }
    Check("a fast call", str.Method("get_Length").Call<int>(hello) == 11);
    var handle = new GcHandle(hello);
    for (int i = 0; i < 5; i++) Il2Cpp.Api.gc_collect(0);
    Check("a handle keeps its object", handle.Target == hello && Il2Cpp.ToManaged(handle.Target) == "  höt dög  ");
    nint list = Il2Cpp.StringArray(["a", "b"]);
    Check("a game array", Il2Cpp.ArrayLength(list) == 2 && Il2Cpp.ToManaged(Il2Cpp.ArrayData<nint>(list)[1]) == "b");
    Check("a static field", Il2Cpp.ToManaged(str.Field("Empty").GetStaticObject()) == "");
    var v = new H3Lib.Unity.Vector3(3, 0, 4);
    Il2CppMethod magnitude = Il2CppClass.Find("UnityEngine", "Vector3").Method("get_magnitude");
    Check("a function of the game's Vector3", *(float*)Il2Cpp.Unbox(magnitude.InvokeRaw((nint)(&v), null)) == 5);
    Check("the field behind an event", !Il2CppClass.Find("Footlong", "Interactable").TryField("OnGrab").IsNull);

    // --- every class ---
    var dump = JsonDocument.Parse(File.ReadAllBytes(args[1])).RootElement.GetProperty("classes");
    int classes = 0, noClass = 0, methods = 0, noMethod = 0, fields = 0, noField = 0, otherType = 0, structs = 0, otherLayout = 0;
    var examples = new List<string>();
    void Example(string s) => examples.Add(s);
    var known = new Dictionary<string, Il2CppClass>();
    foreach (JsonElement c in dump.EnumerateArray())
    {
        string asm = c.GetProperty("asm").GetString()!, name = c.GetProperty("name").GetString()!, ns = c.GetProperty("ns").GetString()!;
        if (!(asm.StartsWith("Footlong") || asm.StartsWith("UnityEngine")) || name.Contains('<') || name.Contains('$') || name.Contains('`')) continue;
        string? outer = c.TryGetProperty("declaring", out JsonElement d) ? d.GetString() : null;
        if (outer != null && (outer.Contains('<') || outer.Contains('`') || outer.Contains('$'))) continue;
        classes++;
        Il2CppClass k;
        said.Clear();
        if (outer == null) k = Il2CppClass.TryFind(ns, name);
        else
        {
            string[] parts = outer.Split('/', '+');
            int dot = parts[0].LastIndexOf('.');
            k = Il2CppClass.TryFind(dot < 0 ? "" : parts[0][..dot], parts[0][(dot + 1)..]);
            foreach (string p in parts.Skip(1)) k = k.TryNested(p);
            k = k.TryNested(name);
        }
        if (k.IsNull) { noClass++; Example("no class " + (outer ?? ns) + "." + name); continue; }
        var have = new HashSet<string>(k.Methods().Select(m => m.Name + "(" + string.Join("|", Enumerable.Range(0, m.ParamCount).Select(m.ParamTypeName)) + ")"));
        if (c.TryGetProperty("methods", out JsonElement ms))
            foreach (JsonElement m in ms.EnumerateArray())
            {
                string n = m.GetProperty("name").GetString()!;
                if (n.Contains('<') || n.Contains('$') || n.Contains("__codegen")) continue;
                methods++;
                var ps = m.TryGetProperty("params", out JsonElement pp) ? pp.EnumerateArray().Select(p => (p.TryGetProperty("type", out JsonElement t) ? t : p).GetProperty("name").GetString()!) : [];
                string want = n + "(" + string.Join("|", ps) + ")";
                if (!have.Contains(want)) { noMethod++; Example($"no method {k}.{want}; has {string.Join(" ", have.Where(x => x.StartsWith(n + "(")))}"); }
            }
        bool isStruct = c.GetProperty("kind").GetString() == "struct", same = true;
        if (c.TryGetProperty("fields", out JsonElement fs))
            foreach (JsonElement f in fs.EnumerateArray())
            {
                string n = f.GetProperty("name").GetString()!;
                fields++;
                Il2CppField field = k.TryField(n);
                if (field.IsNull) { noField++; Example($"no field {k}.{n}"); continue; }
                string type = f.GetProperty("type").GetProperty("name").GetString()!, now = Il2Cpp.Str(Il2Cpp.Api.type_get_name(Il2Cpp.Api.field_get_type(field.Ptr)))!;
                if (type != now) { otherType++; Example($"other type {k}.{n}: {type} is {now}"); }
                bool isStatic = f.TryGetProperty("static", out JsonElement st) && st.GetBoolean();
                if (isStruct && !isStatic && f.TryGetProperty("offset", out JsonElement o) && o.GetInt32() != (int)field.Offset) { same = false; Example($"other place {k}.{n}: {o.GetInt32()} is {field.Offset}"); }
            }
        if (isStruct) { structs++; if (!same) otherLayout++; }
    }
    Console.WriteLine($"{classes} classes: {noClass} not found. {methods} methods: {noMethod} not found. {fields} fields: {noField} not found, {otherType} of another type. {structs} structs: {otherLayout} laid out otherwise.");
    File.WriteAllLines(Path.Combine(Path.GetTempPath(), "mono-check.txt"), examples);
    foreach (var g in examples.GroupBy(e => string.Join(" ", e.Split(' ').Take(2)))) { Console.WriteLine($"-- {g.Key}: {g.Count()}, in the game's own classes {g.Count(e => e.Contains(" Footlong"))}"); foreach (string e in g.Where(e => e.Contains(" Footlong")).Concat(g).Distinct().Take(7)) Console.WriteLine("   " + e[..Math.Min(e.Length, 220)]); }
    Console.WriteLine($"done, {bad} failed");
    Console.Out.Flush();
    Environment.Exit(bad);
}
