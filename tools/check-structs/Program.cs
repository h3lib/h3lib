using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;

// Checks every generated struct, and H3Lib.Unity's hand-written ones, against the game's sizes in
// metadata/h3dump.json. A struct whose C# size differs would corrupt memory when passed by reference.
// Usage: dotnet run --project tools/check-structs -- metadata/h3dump.json
static class Program
{
    static readonly MethodInfo SizeOf = typeof(Unsafe).GetMethod(nameof(Unsafe.SizeOf))!;

    static int Main(string[] args)
    {
        var sizes = new Dictionary<string, int>();
        using (var doc = JsonDocument.Parse(File.ReadAllBytes(args[0])))
            foreach (var c in doc.RootElement.GetProperty("classes").EnumerateArray())
                if (c.TryGetProperty("size", out var size))
                    sizes[c.GetProperty("ns").GetString() + "." + c.GetProperty("name").GetString()] = size.GetInt32();

        int ok = 0, bad = 0;
        void Check(Type t, int want)
        {
            int got;
            try { got = (int)SizeOf.MakeGenericMethod(t).Invoke(null, null)!; }
            catch (Exception e) { Console.WriteLine($"BAD {t.FullName}: {(e.InnerException ?? e).Message}"); bad++; return; }
            if (got == want) ok++;
            else { Console.WriteLine($"BAD {t.FullName}: C# {got} bytes, game {want}"); bad++; }
        }

        foreach (Type t in typeof(Program).Assembly.GetTypes().Where(t => t.IsValueType && !t.IsEnum))
        {
            // Generated: the generator wrote the game's size into StructLayout.
            if (t.Namespace?.StartsWith("H3Game") == true && !t.IsNested) Check(t, t.StructLayoutAttribute!.Size);
            else if (t.Namespace == "H3Lib.Unity") Check(t, sizes["UnityEngine." + t.Name]);
        }
        Console.WriteLine($"{ok} structs match the game, {bad} don't");
        return bad == 0 && ok > 0 ? 0 : 1;
    }
}
