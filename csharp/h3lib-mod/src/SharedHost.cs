using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace H3Lib;

// Runs the mods that share this library. native/host.c starts .NET and calls Start from its load(), and the function that
// gives back from late_load(). Each mod is a .so with its DLL inside (native/stub.c), which signed up in its setup().
static unsafe class SharedHost
{
    // The same as in native/stub.h.
    [StructLayout(LayoutKind.Sequential)]
    struct Stub
    {
        public uint Form;
        public uint Taken;
        public byte* Id;
        public byte* Dll;
        public long Size;
        public Stub* Next;
    }

    const uint KnownForm = 1;

    static readonly List<Mod> running = [];

    static void Start(nint firstStub, out nint lateLoad)
    {
        lateLoad = (nint)(delegate* unmanaged<void>)&LateLoad;
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception why) Log.Error("nothing caught this, and the game will stop", why);
        };
        Log.Info($"H3Lib {H3LibInfo.Version}, {RuntimeInformation.FrameworkDescription}");
        if (!Il2Cpp.Init())
        {
            Log.Error("il2cpp not available, no mod is started");
            return;
        }
        // Without this, an exception in an "async void" function, such as an async button, kills the game.
        Try("GameTask can't start", GameTask.Start);
        Il2Cpp.WithThread(() =>
        {
            if (H3LibInfo.WrongGame != "") Log.Warn($"made for game {H3LibInfo.MadeFor}, and this is {H3LibInfo.Game}: something may be missing");
            if (HubBoardWanted()) Try("Hub Board can't start", () => Begin(new HubBoard.HubBoardMod(), "hubboard", H3LibInfo.Version));
        });

        var stubs = new List<nint>();
        for (var s = (Stub*)firstStub; s != null; s = s->Next) stubs.Add((nint)s);
        stubs.Reverse();   // each put itself in front
        foreach (nint s in stubs) Load((Stub*)s);
        Log.Info($"{running.Count} mods run: {string.Join(", ", running.Select(m => m.Id))}");
    }

    static void Load(Stub* stub)
    {
        string id = Native.FromUtf8(stub->Id) ?? "?";
        stub->Taken = 1;
        if (stub->Form != KnownForm)
        {
            Log.Error($"{id} was built for another H3Lib than {H3LibInfo.Version}; it is not started");
            return;
        }
        try
        {
            using var dll = new UnmanagedMemoryStream(stub->Dll, stub->Size);
            Assembly assembly = AssemblyLoadContext.Default.LoadFromStream(dll);
            Version ours = typeof(Mod).Assembly.GetName().Version!;
            if (assembly.GetReferencedAssemblies().FirstOrDefault(a => a.Name == "H3Lib")?.Version is { } needs && needs > ours)
            {
                Log.Error($"{id} needs H3Lib {needs.ToString(3)} or newer, and this is {ours.ToString(3)}; it is not started");
                return;
            }
            H3ModAttribute about = assembly.GetCustomAttribute<H3ModAttribute>() ?? throw new InvalidDataException("its DLL doesn't say which class to start");
            ModIdentity.Add(new ModIdentity(about.Id, about.Tag, assembly));
            Il2Cpp.WithThread(() => Begin((Mod)Activator.CreateInstance(about.Type)!, about.Id, about.Version));
        }
        catch (Exception e)
        {
            Log.Error($"{id} can't start", e is TargetInvocationException { InnerException: { } inner } ? inner : e);
        }
    }

    static void Begin(Mod mod, string id, string version)
    {
        mod.Id = id;
        mod.Version = version;
        mod.RunSetup();
        mod.RunLoad();
        running.Add(mod);
    }

    // It was a mod of its own; two of them would fight over the board.
    static bool HubBoardWanted() =>
        Config.Load(ModData.Combine("h3lib.cfg")).GetBool("hub_board", true) && !File.Exists(ModData.Combine("Modloader/early_mods/libhubboard.so"));

    [UnmanagedCallersOnly]
    static void LateLoad()
    {
        foreach (Mod mod in running) Try($"late_load of {mod.Id} failed", () => Il2Cpp.WithThread(mod.RunLateLoad));
    }

    static void Try(string otherwise, Action run)
    {
        try
        {
            run();
        }
        catch (Exception e)
        {
            Log.Error(otherwise, e);
        }
    }
}
