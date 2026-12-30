using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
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
// An exception thrown out of any of these is caught and logged, and the later ones are not called. What the
// mod had already set up (hooks, GameLoop) keeps running.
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

// In a mod's DLL, written by the build from its mod.json and .csproj.
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class H3ModAttribute(string id, string version, string tag, Type type) : Attribute
{
    public string Id { get; } = id;
    public string Version { get; } = version;
    public string Tag { get; } = tag;
    public Type Type { get; } = type;
}

// One mod, for what goes under its name: log lines, icons, models, its part of the wrist menu.
sealed class ModIdentity(string id, string tag, Assembly assembly)
{
    public readonly string Id = id, Tag = tag;
    public readonly byte[] TagBytes = Native.Utf8Z(tag);
    public readonly Assembly Assembly = assembly;
    public string Title = id;   // on the wrist menu

    // The library itself, and in a mod with the library compiled into it, that mod.
    public static ModIdentity Library { get; private set; } = new("h3lib", "H3Lib", typeof(ModIdentity).Assembly);

    internal static void SetOnly(string id, string tag) => Library = new(id, tag, typeof(ModIdentity).Assembly);

#if H3LIB_SHARED
    static volatile Dictionary<Assembly, ModIdentity> mods = [];

    internal static void Add(ModIdentity mod) => mods = new(mods) { [mod.Assembly] = mod };

    public static ModIdentity Of(Assembly assembly) => mods.GetValueOrDefault(assembly, Library);

    // The mod whose code is running: the nearest on the stack. It takes a while, so not for every frame.
    public static ModIdentity Current => Nearest(new StackTrace(1, false)) ?? Library;

    // The mod an exception came from.
    public static ModIdentity Of(Exception e) => Nearest(new StackTrace(e, false)) ?? Current;

    static ModIdentity? Nearest(StackTrace trace)
    {
        foreach (StackFrame frame in trace.GetFrames())
            if (frame.GetMethod()?.DeclaringType?.Assembly is { } assembly && mods.TryGetValue(assembly, out ModIdentity? mod)) return mod;
        return null;
    }
#else
    public static ModIdentity Of(Assembly assembly) => Library;
    public static ModIdentity Current => Library;
    public static ModIdentity Of(Exception e) => Library;
#endif
}

// Called by the generated exports (obj\H3ModEntry.g.cs) of a mod with the library compiled into it. Not for use from mods.
public static unsafe class ModHost
{
    static Mod? _mod;

    public static void Setup<T>(CModInfo* info, string id, string version, string tag) where T : Mod, new()
    {
        info->Id = Native.Leak(id);
        info->VersionString = Native.Leak(version);
        info->VersionLong = 0;
        ModIdentity.SetOnly(id, tag);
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
            // Without this, an exception in an "async void" function, such as an async button, kills the game.
            try
            {
                GameTask.Start();
            }
            catch (Exception e)
            {
                Log.Error("GameTask can't start", e);
            }
            Il2Cpp.WithThread(() =>
            {
                if (H3LibInfo.WrongGame != "") Log.Warn($"made for game {H3LibInfo.MadeFor}, and this is {H3LibInfo.Game}: something may be missing");
                _mod.RunLoad();
            });
        }
        catch (Exception e)
        {
            Log.Error("load failed, mod inactive", e);
            _mod = null;
        }
    }

    public static void LateLoad()
    {
        if (_mod == null) return;
        try
        {
            Il2Cpp.WithThread(_mod.RunLateLoad);
        }
        catch (Exception e)
        {
            Log.Error("late_load failed", e);
        }
    }
}

// MadeFor, the game version the wrappers were generated from, is in generated/H3Lib.Game.g.cs.
public static partial class H3LibInfo
{
    public const string Version = "0.18.0";

    static string? _game;

    // The version of the running game, like "20261221A". From OnLoad on.
    public static string Game => _game ??= H3Game.UnityEngine.Application.version ?? "";

    // For errors about something the game doesn't have: "" in the version the mod was made for.
    internal static string WrongGame
    {
        get
        {
            try
            {
                return Game == MadeFor ? "" : $" (this mod was made for game {MadeFor}, and this is {Game})";
            }
            catch (Exception)
            {
                return "";
            }
        }
    }
}
