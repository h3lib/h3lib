using System;
using System.Runtime.InteropServices;

namespace H3Lib;

// Base class of a C# mod. Name it in the mod's .csproj (<H3ModClass>MyMod.MyMod</H3ModClass>);
// the build generates the setup/load/late_load exports that create it and call these.
//
//   public sealed class MyMod : Mod
//   {
//       protected override void OnLoad() { ... find classes, install hooks ... }
//   }
//
// An exception thrown out of any of these is caught and logged, and the mod goes inactive.
public abstract class Mod
{
    public string Id { get; internal set; } = "";
    public string Version { get; internal set; } = "";

    // The loader has just loaded the .so. il2cpp is NOT usable yet: no game classes here.
    protected virtual void OnSetup() { }

    // il2cpp is ready (Il2Cpp.Init succeeded): find classes and methods, install hooks.
    protected virtual void OnLoad() { }

    // After every mod's load.
    protected virtual void OnLateLoad() { }

    internal void RunSetup() => OnSetup();
    internal void RunLoad() => OnLoad();
    internal void RunLateLoad() => OnLateLoad();
}

// What the loader passes to setup(): fill in id and version.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct CModInfo
{
    public byte* Id;
    public byte* VersionString;
    public ulong VersionLong;
}

// Called by the generated exports (obj\H3ModEntry.g.cs). Not for use from mods.
public static unsafe class ModHost
{
    static Mod? _mod;

    public static void Setup<T>(CModInfo* info, string id, string version, string tag) where T : Mod, new()
    {
        info->Id = Native.Leak(id);
        info->VersionString = Native.Leak(version);
        info->VersionLong = 0;
        Log.SetTag(tag);
        try
        {
            _mod = new T { Id = id, Version = version };
            Log.Info($"setup {id} {version} (H3Lib {H3LibInfo.Version}, {RuntimeInformation.FrameworkDescription})");
            _mod.RunSetup();
        }
        catch (Exception e)
        {
            Log.Error("setup failed, mod inactive", e);
            _mod = null;
        }
    }

    public static void Load()
    {
        if (_mod == null) return;
        try
        {
            if (!Il2Cpp.Init())
            {
                Log.Error("il2cpp not available, mod inactive");
                _mod = null;
                return;
            }
            OnGameThread(_mod.RunLoad);
        }
        catch (Exception e)
        {
            Log.Error("load failed, mod inactive", e);
            _mod = null;
        }
    }

    // The loader calls us on a thread the game's garbage collector doesn't know. Were it to start there,
    // because we or a class we look up needs memory, it would abort the game. So introduce the thread.
    static void OnGameThread(Action run)
    {
        nint attached = Il2Cpp.Api.thread_current() == 0 ? Il2Cpp.Api.thread_attach(Il2Cpp.Api.domain_get()) : 0;
        try
        {
            run();
        }
        finally
        {
            if (attached != 0) Il2Cpp.Api.thread_detach(attached);
        }
    }

    public static void LateLoad()
    {
        if (_mod == null) return;
        try
        {
            OnGameThread(_mod.RunLateLoad);
        }
        catch (Exception e)
        {
            Log.Error("late_load failed", e);
        }
    }
}

public static class H3LibInfo
{
    public const string Version = "0.10.0";
}
