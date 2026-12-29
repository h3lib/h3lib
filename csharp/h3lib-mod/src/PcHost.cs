using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;

namespace H3Lib;

// The start in a game on PC (csharp/h3lib-pc). Mods are the same .qmod files as on Quest: the DLL inside a mod's .so runs as it is.
static unsafe partial class SharedHost
{
    // Plugin.cs has the same struct.
    [StructLayout(LayoutKind.Sequential)]
    struct PcStart
    {
        public delegate* unmanaged[Cdecl]<int, byte*, byte*, void> Log;
        public byte* Mods;
        public byte* Data;
    }

    static PcStart pc;

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    static void StartOnPc(PcStart* start)
    {
        pc = *start;
        H3Lib.Log.OnPc = (level, tag, text) =>
        {
            fixed (byte* g = Native.Utf8Z(tag))
            fixed (byte* t = Native.Utf8Z(text)) pc.Log(level, g, t);
        };
        try
        {
            ModData.Folder = Native.FromUtf8(pc.Data)!.Replace('\\', '/');
            Directory.CreateDirectory(ModData.Folder);
            if (!Il2Cpp.Init()) return;
            MonoBridge.Connect();
            Stub* first = null;
            foreach (string file in Directory.GetFiles(Native.FromUtf8(pc.Mods)!, "*.qmod", SearchOption.AllDirectories).OrderDescending())
                Try($"{Path.GetFileName(file)} can't be read", () => first = Read(file, first));
            Start((nint)first, out _);
            foreach (Mod mod in Running) Try($"late_load of {mod.Id} failed", mod.RunLateLoad);
        }
        catch (Exception e)
        {
            H3Lib.Log.Error("H3Lib can't start", e);
        }
    }

    // The mods in a .qmod, in front of next.
    static Stub* Read(string file, Stub* next)
    {
        using ZipArchive zip = ZipFile.OpenRead(file);
        foreach (ZipArchiveEntry entry in zip.Entries.Where(e => e.Name.EndsWith(".so")))
        {
            using var copy = new MemoryStream();
            using (Stream so = entry.Open()) so.CopyTo(copy);
            byte[] bytes = copy.ToArray();
            int at = FindDll(bytes, out int size);
            if (at < 0)
            {
                Problems[entry.Name] = "Not made for PC";
                H3Lib.Log.Warn($"{Path.GetFileName(file)}: {entry.Name} isn't a mod that shares H3Lib, so it can't run on PC");
                continue;
            }
            // Kept as long as the game runs, as on Quest.
            byte* dll = (byte*)NativeMemory.Alloc((nuint)size);
            bytes.AsSpan(at, size).CopyTo(new Span<byte>(dll, size));
            var stub = (Stub*)NativeMemory.AllocZeroed((nuint)sizeof(Stub));
            *stub = new Stub { Form = KnownForm, Id = Native.Leak(Path.GetFileNameWithoutExtension(entry.Name)[3..]), Dll = dll, Size = size, Next = next };
            next = stub;
        }
        return next;
    }

    // native/stub.c puts it at a multiple of 16. How long it is follows from its table of sections. -1 if there is none.
    static int FindDll(byte[] so, out int size)
    {
        size = 0;
        for (int at = 0; at + 0x100 < so.Length; at += 16)
        {
            if (so[at] != 'M' || so[at + 1] != 'Z') continue;
            int pe = at + BitConverter.ToInt32(so, at + 0x3C);
            if (pe < at || pe + 24 > so.Length || BitConverter.ToUInt32(so, pe) != 0x4550) continue;
            int sections = BitConverter.ToUInt16(so, pe + 6), table = pe + 24 + BitConverter.ToUInt16(so, pe + 20);
            for (int i = 0; i < sections; i++)
                size = Math.Max(size, BitConverter.ToInt32(so, table + i * 40 + 16) + BitConverter.ToInt32(so, table + i * 40 + 20));
            if (size > 0 && at + size <= so.Length) return at;
        }
        return -1;
    }
}
