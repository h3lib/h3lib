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
static unsafe partial class SharedHost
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

    public static readonly List<Mod> Running = [];

    // Why a mod isn't running, by id. Hub Board shows it.
    public static readonly Dictionary<string, string> Problems = [];

    static void Start(nint firstStub, out nint lateLoad)
    {
        lateLoad = (nint)(delegate* unmanaged<void>)&LateLoad;
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception why) Log.Error("nothing caught this, and the game will stop", why);
        };
        Log.Info($"H3Lib {H3LibInfo.Version}, {RuntimeInformation.FrameworkDescription}");
        // From native/host.c, where /sdcard/ModData can't be used.
        if (Environment.GetEnvironmentVariable("H3LIB_DATA") is { Length: > 0 } data)
            Try("the folder for settings can't be made", () => Directory.CreateDirectory(ModData.Folder = data));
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
            Try("h3lib.cfg can't be made", HubBoard.MakeSettings);
            Try("Hub Board can't start", HubBoard.Start);
        });

        var stubs = new List<nint>();
        for (var s = (Stub*)firstStub; s != null; s = s->Next) stubs.Add((nint)s);
        stubs.Reverse();   // each put itself in front
        foreach (nint s in stubs) Load((Stub*)s);
        Log.Info($"{Running.Count} mods run: {string.Join(", ", Running.Select(m => m.Id))}");
    }

    static void Load(Stub* stub)
    {
        string id = Native.FromUtf8(stub->Id) ?? "?";
        stub->Taken = 1;
        if (stub->Form != KnownForm)
        {
            Problems[id] = $"Built for another H3Lib than {H3LibInfo.Version}";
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
                Problems[id] = $"Needs H3Lib {needs.ToString(3)} or newer";
                Log.Error($"{id} needs H3Lib {needs.ToString(3)} or newer, and this is {ours.ToString(3)}; it is not started");
                return;
            }
            H3ModAttribute about = assembly.GetCustomAttribute<H3ModAttribute>() ?? throw new InvalidDataException("its DLL doesn't say which class to start");
            ModIdentity.Add(new ModIdentity(about.Id, about.Tag, assembly));
            Il2Cpp.WithThread(() => Begin((Mod)Activator.CreateInstance(about.Type)!, about.Id, about.Version));
        }
        catch (Exception e)
        {
            Exception why = e is TargetInvocationException { InnerException: { } inner } ? inner : e;
            Problems[id] = $"Can't start: {why.Message.Split('\n')[0]}";
            Log.Error($"{id} can't start", why);
        }
    }

    static void Begin(Mod mod, string id, string version)
    {
        mod.Id = id;
        mod.Version = version;
        mod.RunSetup();
        mod.RunLoad();
        Running.Add(mod);
    }

    [UnmanagedCallersOnly]
    static void LateLoad()
    {
        foreach (Mod mod in Running) Try($"late_load of {mod.Id} failed", () => Il2Cpp.WithThread(mod.RunLateLoad));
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
