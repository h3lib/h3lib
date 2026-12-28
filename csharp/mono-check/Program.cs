// Can .NET 10 run in one process with the Mono of Unity (RETUBED) and call into it, as H3Lib does with il2cpp? Yes, 2026-12-28.
// dotnet run -- D:\RETUBED\app\app\player\RETUBED
using System;
using System.Runtime.InteropServices;
using System.Text;
unsafe
{
    string p = args[0];
    nint lib = NativeLibrary.Load(p + @"\MonoBleedingEdge\EmbedRuntime\mono-2.0-bdwgc.dll");
    nint F(string n) => NativeLibrary.GetExport(lib, "mono_" + n);
    byte* U(string s) => (byte*)Marshal.StringToCoTaskMemUTF8(s);
    ((delegate* unmanaged<byte*, byte*, void>)F("set_dirs"))(U(p + @"\RETUBED_Data\Managed"), U(p + @"\MonoBleedingEdge\etc"));
    ((delegate* unmanaged<byte*, void>)F("set_assemblies_path"))(U(p + @"\RETUBED_Data\Managed"));
    nint domain = ((delegate* unmanaged<byte*, byte*, nint>)F("jit_init_version"))(U("test"), U("v4.0.30319"));
    Console.WriteLine($"{RuntimeInformation.FrameworkDescription}; Mono domain {(domain != 0 ? "ok" : "FAILED")}");
    nint corlib = ((delegate* unmanaged<nint>)F("get_corlib"))();
    nint Class(string ns, string n) => ((delegate* unmanaged<nint, byte*, byte*, nint>)F("class_from_name"))(corlib, U(ns), U(n));
    nint Method(nint k, string n, int c) => ((delegate* unmanaged<nint, byte*, int, nint>)F("class_get_method_from_name"))(k, U(n), c);
    var invoke = (delegate* unmanaged<nint, nint, void**, nint*, nint>)F("runtime_invoke");
    var chars = (delegate* unmanaged<nint, char*>)F("string_chars");
    var length = (delegate* unmanaged<nint, int>)F("string_length");
    var toString = (delegate* unmanaged<nint, nint*, nint>)F("object_to_string");
    nint Str(string s) { fixed (char* c = s) return ((delegate* unmanaged<nint, char*, int, nint>)F("string_new_utf16"))(domain, c, s.Length); }
    string Text(nint s) => new(chars(s), 0, length(s));
    nint exc = 0;
    nint str = Class("System", "String");

    nint r = invoke(Method(Class("System", "Environment"), "get_Version", 0), 0, null, &exc);
    Console.WriteLine("the game side's version: " + Text(toString(r, &exc)));
    nint hello = Str("  hi from .NET 10  ");
    Console.WriteLine($"a call on a game string: '{Text(invoke(Method(str, "Trim", 0), hello, null, &exc))}'");

    int bad = 0, total = 200_000;
    nint sub = Method(str, "Substring", 1), len = Method(str, "get_Length", 0);
    for (int i = 0; i < total; i++)
    {
        exc = 0; int at = i % 3 == 0 ? 500 : 2; void* a = &at;
        nint got = invoke(sub, hello, &a, &exc);          // every third one throws in Mono
        if ((exc != 0) != (at == 500)) bad++;
        if (i % 1000 == 0) { try { ((string)null).ToString(); bad++; } catch (NullReferenceException) { } }   // and one in .NET 10
        if (i % 20000 == 0) { GC.Collect(); ((delegate* unmanaged<int, void>)F("gc_collect"))(0); }
    }
    Console.WriteLine($"{total} calls, a third throwing, with both garbage collectors: {bad} wrong");

    // A null reference inside Mono's own compiled code: a hardware fault that only Mono may handle.
    int faults = 0; nint compare = Method(Class("System", "Version"), "CompareTo", 1);
    nint hash = Method(Class("System.Collections", "ArrayList"), "get_Count", 0), list = Class("System.Collections", "ArrayList");
    nint raw = ((delegate* unmanaged<nint, nint, nint>)F("object_new"))(domain, list);   // no constructor: its array is null
    nint add = Method(list, "Reverse", 0), add1 = Method(list, "Add", 1);
    for (int i = 0; i < 1000; i++) { exc = 0; void* a = (void*)hello; invoke(add1, raw, &a, &exc); if (exc != 0) faults++; }
    exc = exc == 0 ? 0 : exc; nint none = 0;
    Console.WriteLine($"null references inside Mono, caught: {faults} of 1000: {(exc == 0 ? "" : Text(toString(exc, &none)).Split('\n')[0])}");

    nint code = ((delegate* unmanaged<nint, nint>)F("compile_method"))(len);
    Console.WriteLine($"a method's code can be found, for hooks: {code != 0}");
    Console.WriteLine("done");
}
