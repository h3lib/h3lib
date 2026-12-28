// Checks H3Lib's layer for Mono against RETUBED's game files without starting the game: .NET 10 and the game's Mono in one process,
// and every class of h3dump.json, as the Quest game has them, looked up through H3Lib. Build H3Lib first (h3lib-mod\build.ps1).
// dotnet run -c Release -- D:\RETUBED\app\recompdata\game ..\..\metadata\h3dump.json ..\h3lib-pc\bin\Release\netstandard2.1\H3Lib.PC.dll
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

    // --- hooks and events, with the plugin's part of it (h3lib-pc) ---
    string core = game + @"\..\mods\BepInEx\core";
    foreach (string f in Directory.GetFiles(core, "*.dll").Append(Path.GetFullPath(args[2]))) ((delegate* unmanaged<nint, byte*, nint>)F("domain_assembly_open"))(domain, U(f));
    MonoBridge.Connect();
    Il2CppClass mathf = Il2CppClass.Find("UnityEngine", "Mathf"), vector = Il2CppClass.Find("UnityEngine", "Vector3"), rect = Il2CppClass.Find("UnityEngine", "Rect");
    Il2CppMethod clamp = mathf.Method("Clamp", "System.Single", "System.Single", "System.Single"), clamp01 = mathf.Method("Clamp01", "System.Single");
    float Clamp(float a, float b, float c) => Il2Cpp.Unbox<float>(clamp.Invoke(0, Arg.Of(&a), Arg.Of(&b), Arg.Of(&c)));
    var seen = new List<string>();
    HookListener one = Hook.Before(clamp, (float a, float b, float c) => seen.Add($"before {a} {b} {c}"));
    HookListener two = Hook.After(clamp, (float a, float b, float c, HookCall<float> call) => seen.Add($"after {call.Result}"));
    Check("a hook sees what goes in and comes out", Clamp(7, 0, 5) == 5 && string.Join(", ", seen) == "before 7 0 5, after 5");
    HookListener change = Hook.Before(clamp, (HookArg<float> a) => a.Value = 3);
    Check("a hook changes an argument", Clamp(7, 0, 5) == 3);
    change.Stop();
    HookListener more = Hook.After(clamp, (float a, float b, float c, HookCall<float> call) => call.Result *= 10);
    Check("a hook changes the result", Clamp(7, 0, 5) == 50);
    more.Stop();
    HookListener skip = Hook.Before(clamp, (float a, float b, float c, HookCall<float> call) => call.Skip(-1));
    Check("a hook skips the method", Clamp(7, 0, 5) == -1);
    skip.Stop();
    one.Stop();
    two.Stop();
    Check("and it is as before without them", Clamp(7, 0, 5) == 5);
    HookListener direct = Hook.After(clamp01, (float a, HookCall<float> call) => call.Result = 0.25f);
    float t01 = 9;
    var from = new H3Lib.Unity.Vector3(0, 0, 0);
    var to = new H3Lib.Unity.Vector3(4, 8, 12);
    var lerped = *(H3Lib.Unity.Vector3*)Il2Cpp.Unbox(vector.Method("Lerp", "UnityEngine.Vector3", "UnityEngine.Vector3", "System.Single").Invoke(0, Arg.Of(&from), Arg.Of(&to), Arg.Of(&t01)));
    Check($"a call that the game's own code makes is seen too ({lerped.x} {lerped.y} {lerped.z})", lerped.x == 1 && lerped.z == 3);
    direct.Stop();
    HookListener box = Hook.Before(rect.Method("set_width", "System.Single"), (HookArg<H3Lib.Unity.Rect> r, HookArg<float> w) => w.Value += r.Value.width);
    var area = new H3Lib.Unity.Rect(0, 0, 10, 10);
    float wider = 5;
    rect.Method("set_width", "System.Single").Invoke((nint)(&area), Arg.Of(&wider));
    Check($"a method of a struct ({area.width})", area.width == 15);
    Il2CppMethod trim = str.Method("Trim");
    HookListener trimmed = Hook.After(trim, (nint self, HookCall<string> call) => call.Result += "!");
    Check("a method that gives back a text", Il2Cpp.ToManaged(trim.Invoke(hello)) == "höt dög!");
    trimmed.Stop();
    Il2CppMethod sub = str.Method("Substring", "System.Int32");
    int afterRan = 0;
    HookListener throws = Hook.After(sub, (nint self, int n) => afterRan++);
    try { sub.Invoke(hello, Arg.Of(&far)); Check("an exception goes through a hook", false); }
    catch (Il2CppException) { sub.Invoke(hello, Arg.Of(&at)); Check("an exception goes through a hook, which works afterwards", afterRan == 1); }
    var clock = System.Diagnostics.Stopwatch.StartNew();
    for (int i = 0; i < 100000; i++) sub.Invoke(hello, Arg.Of(&at));
    Check($"100000 hooked calls, {clock.Elapsed.TotalMilliseconds / 100:0.00} microseconds each", afterRan == 100001);

    Il2CppClass button = Il2CppClass.Find("UnityEngine.Events", "UnityEvent");
    nint clicked = button.New();
    button.Method(".ctor").Invoke(clicked);
    int clicks = 0;
    button.Method("AddListener", "UnityEngine.Events.UnityAction").Invoke(clicked, GameDelegate.UnityAction(hello, () => clicks++));
    button.Method("Invoke").Invoke(clicked);
    Check("a button's click", clicks == 1);
    Il2CppClass scenes = Il2CppClass.Find("UnityEngine.SceneManagement", "SceneManager");
    string got = "";
    GameListener log = GameEvent.Listen(scenes, 0, "sceneLoaded", (ref EventValues v) => got = $"{v.Whole(GameItem.Value<long>())} {v.Whole(GameItem.Value<int>())}");
    long scene = 77;
    int mode = 1;
    scenes.Method("Internal_SceneLoaded", "UnityEngine.SceneManagement.Scene", "UnityEngine.SceneManagement.LoadSceneMode").Invoke(0, Arg.Of(&scene), Arg.Of(&mode));
    Check($"an event of the game with values ({got})", got == "77 1");
    log.Stop();
    Check("nothing was logged as an error: " + string.Join("; ", said), said.Count == 0);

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
