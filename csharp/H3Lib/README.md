# H3Lib (C#) 0.2

Write H3VR2 mods in C#. H3Lib is the C# side of [h3lib](../../h3lib): the same il2cpp access,
hooks, logging and config, plus typed wrappers for every class of the game's own code, generated
from its metadata, so game code reads like C#:

```csharp
using VendOS = H3Game.Footlong.VendOS.VendOS;

var vendos = new VendOS(self);
if (vendos.InHubMode && vendos.Vendo?.SpawnShelfExtended == false)
    vendos.Vendo.transform.position += Vector3.up;
```

A mod is compiled ahead of time with .NET NativeAOT into an arm64 Android `.so` that exports
`setup`/`load`/`late_load`, so H3MP2's loader loads it like a C++ mod. Each mod carries its own
small .NET runtime (about 1 MB); there is no JIT and nothing to install on the device.

Tested on 2026-12-20 on the XR simulator (game 20261210B): two C# mods and C++ MODR in one game,
hooks chained across all three, and the C# Sandbox Vendo, written on the generated wrappers, with a
log identical line for line to the C++ one.

## A mod

```
mymod/
  mod.json          id, version, name...; modFiles must be ["lib<id>.so"]
  MyMod.csproj
  build.ps1
  src/MyMod.cs
```

`MyMod.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <RootNamespace>MyMod</RootNamespace>
    <H3ModClass>MyMod.MyMod</H3ModClass>   <!-- the Mod subclass to create -->
    <H3ModTag>MyMod</H3ModTag>             <!-- log tag; defaults to the mod id -->
  </PropertyGroup>
  <Import Project="..\H3Lib\H3Lib.targets" />
</Project>
```

`build.ps1`:

```powershell
param([string]$Ndk = $env:ANDROID_NDK_HOME)
& "$PSScriptRoot\..\H3Lib\build-mod.ps1" -ModDir $PSScriptRoot -Ndk $Ndk
```

`src/MyMod.cs`:

```csharp
using System;
using System.Runtime.InteropServices;
using H3Lib;
using VendOS = H3Game.Footlong.VendOS.VendOS;

namespace MyMod;

public sealed unsafe class MyMod : Mod
{
    static delegate* unmanaged<nint, nint, void> origStart;

    protected override void OnLoad()
    {
        origStart = (delegate* unmanaged<nint, nint, void>)Hook.Install(VendOS.Methods.Start,
            (delegate* unmanaged<nint, nint, void>)&StartHook);
        Log.Info("hooked VendOS.Start");
    }

    [UnmanagedCallersOnly]
    static void StartHook(nint self, nint method)
    {
        origStart(self, method);
        try
        {
            Log.Info($"vendo started, hub mode {new VendOS(self).InHubMode}");
        }
        catch (Exception e)
        {
            Log.Error("StartHook", e);
        }
    }
}
```

`.\build.ps1` writes `build\<id>.qmod`. The id and version come from `mod.json` only; the build
generates the exports (`obj\H3ModEntry.g.cs`) and compiles H3Lib's sources into the mod.

Examples: [hello-cs](../hello-cs) (test mod) and [sandbox-vendo-cs](../sandbox-vendo-cs)
(Sandbox Vendo in C#).

## Setup

- .NET 10 SDK. `build-mod.ps1` expects `D:\dotnet\dotnet.exe`; pass `-Dotnet` otherwise.
- Android NDK (r30 here): `-Ndk`, `ANDROID_NDK_HOME`, or `D:\Android\android-ndk-r30`.
- The first build downloads the Android NativeAOT runtime pack from nuget.org (`csharp\nuget.config`).

## API

| | |
|---|---|
| `Mod` | Base class. `OnSetup` (il2cpp not ready yet), `OnLoad` (find classes, install hooks), `OnLateLoad`. `Id`, `Version`. An exception out of these is logged and the mod goes inactive. |
| `Log.Info/Warn/Error(text)`, `Log.Error(what, exception)` | Android log under the mod's tag, which Venture copies into `%LOCALAPPDATA%\Venture\logs\runtime-com.rustltd.h3vr2.log`. |
| `Il2CppClass.Find(ns, name)` / `TryFind` | A game class from any assembly. `Find` throws when missing, `TryFind` returns a null class. Both log. |
| `klass.Method(name, paramTypes...)` / `TryMethod` | Non-generic method declared on that class with exactly these il2cpp parameter type names (`"System.Boolean"`, `"UnityEngine.Vector3"`). On failure logs every overload with that name. |
| `klass.Field(name)` / `TryField` | A field. |
| `klass.TypeObject`, `klass.New()`, `klass.Methods()`, `Name`, `FullName`, `Parent` | |
| `method.Call<R>(self)`, `Call<A,R>(self, a)`, `Call<A,B,R>`, `CallVoid(...)`, `CallStatic<...>`, `CallStaticVoid(...)` | Straight to the compiled code, like the game's own calls. Objects as `nint`, value types as themselves. A game exception thrown inside is not caught. |
| `method.Invoke(self, args...)` | Through `il2cpp_runtime_invoke`: game exceptions become `Il2CppException`. Objects as their pointer, value types as a pointer to the value (`Arg.Of(&v)`). Returns the result object (boxed for value types: `Il2Cpp.Unbox<T>`). Checks the argument count. |
| `field.GetObject(obj)` / `SetObject(obj, value)` | Fields holding objects (classes, strings, arrays). |
| `field.Get<T>(obj)` / `Set<T>(obj, value)` | Value-type fields. |
| `Hook.Install(method, replacement)` | Swaps the method's code pointer; returns the old one to call as the original. Chains with other mods' hooks, C++ or C#. |
| `GcHandle`, `GcHandle.KeepForever(obj)` | Keep a game object alive across frames. |
| `Il2Cpp.String(s)`, `Il2Cpp.ToManaged(str)` | Game strings to and from C#. |
| `Il2Cpp.ClassOf(obj)`, `Unbox<T>`, `ArrayData<T>`, `ArrayLength` | |
| `Config.Load(path)`, `ModData.Path`, `ModData.Combine(rel)` | `key=value` config files, same format as the C++ one. `ModData.Path` is `/sdcard/ModData/com.rustltd.h3vr2`. |

### Wrappers

`Il2CppObject` subclasses wrap a game object pointer with C# properties: `X.From(ptr)` (null for 0)
or `new X(ptr)`. They convert to `nint` implicitly and compare by pointer.

**Hand-written, `H3Lib.Unity`:** `UnityObject` (`name`, `Instantiate`, `Destroy`), `GameObject`,
`Component`, `Behaviour` (`enabled`), `MonoBehaviour`, `Transform` (`position`, `localPosition`,
`right`/`forward`/`up`, `parent`, `SetParent`); structs `Vector3` (with operators), `Vector2`,
`Quaternion`, `Color`, `Color32`, `Rect`. These use direct calls.

**Generated, `H3Game.*`:** every non-generic class and enum of the game's Footlong assemblies (2206
types), in namespace `H3Game.<game namespace>`; nested classes are flattened to `Outer_Inner`. So
`Footlong.Vendo` is `H3Game.Footlong.Vendo`, and `Footlong.VendOS.VendOS` is
`H3Game.Footlong.VendOS.VendOS` (an alias, `using VendOS = H3Game.Footlong.VendOS.VendOS;`, reads best).
Each wrapper derives from its game parent's wrapper (the hand-written ones for Unity's core classes) and has:

| | |
|---|---|
| properties | the game's properties, and its fields (private ones too, under their own names: `vendo._vendOS`) |
| methods | the game's methods, static ones as static |
| `Methods.<name>` | each method's `Il2CppMethod`, for `Hook.Install` (overloads: `Name_1`, ...) |
| `GameClass`, `From(ptr)` | |

Calls go through `il2cpp_runtime_invoke`, so a game exception becomes an `Il2CppException` you can
catch, and virtual methods run the object's override. Each method or field is looked up the first
time it's used. Types: primitives and the game's enums as themselves, `string`, the Unity structs
above, wrapped classes as their wrapper, any other object as `nint`. Members using anything else
(by-ref and pointer parameters, other structs, generic parameters) are left out: about 1400 methods,
1600 fields and 270 properties. Unused wrappers are trimmed from the `.so`; a mod stays about 1 MB.

### Regenerating (after a game update)

1. Build `csharp/h3dump` and install it with `tools/run-sim-test.ps1 -Install csharp\h3dump`
   (it dumps at the start screen, no input needed; about 10 s, 47 MB). Remove it afterwards.
2. Move `<ModData>/h3dump.json` to `metadata/h3dump.json` (not in git).
3. `python tools/gen_wrappers.py metadata/h3dump.json csharp/H3Lib/generated` (other assemblies: add
   prefixes, e.g. `Footlong Unity.XR`).

## Gotchas

- **`load()` runs on a thread il2cpp's GC doesn't know.** The loader calls it on the process's main
  thread (tid = pid), not Unity's. If game code allocates enough there to start a garbage collection,
  il2cpp aborts ("Collecting from unknown thread"). Finding classes and installing hooks is fine;
  for heavy work (or creating game objects), hook something Unity calls, such as an `Update`, and do
  it there the first time (see `csharp/h3dump`).

- **Hooks are `[UnmanagedCallersOnly]` static methods.** Their parameters are the compiled
  method's: `self` (instance methods), the parameters (objects as `nint`, value types as
  themselves), then the `MethodInfo*` as a last `nint`. An exception escaping one kills the game:
  wrap the body in `try`/`catch` and make sure the original still runs exactly once.
- **Pointer-swap hooks don't see direct calls.** Unity messages (`Start`, `Update`), virtual calls
  and `runtime_invoke` go through the `MethodInfo`; a non-virtual call compiled into the game jumps
  straight to the original.
- **Game objects are not C# objects.** The game's GC doesn't see an `nint` or a wrapper you keep.
  Keep pointers only as long as the game does, or hold a `GcHandle`.
- **Reference vs value types** in `field_set_value` and `runtime_invoke`: an object is passed as its
  pointer, a value type as a pointer to the value. `GetObject`/`SetObject` vs `Get<T>`/`Set<T>` and
  `Arg.Of(&v)` keep that straight (passing `&obj` crashed MODR 0.1.1-0.1.8).
- **Find methods by exact il2cpp type names**, and pick the non-generic overload
  (`Instantiate(UnityEngine.Object)`, not `Instantiate<T>`). Generic methods are skipped.
- **Venture's libc** lacks some bionic functions. The .NET runtime needs `__sched_cpualloc` and
  friends at start-up; `native/venture_shim.c` provides them inside each `.so`. If the log shows
  `[hle] unimplemented libc.so!<name>`, add that function to the shim.
- **Several C# mods in one game** each run their own runtime and GC. They are linked with
  `-Bsymbolic` so each binds to its own copy of the runtime's exported symbols.
- **Cross-OS NativeAOT** (Windows to Android) isn't supported by .NET; `H3Lib.targets` makes it work
  with `DisableUnsupportedError`, the `linux-bionic-arm64` NativeAOT pack paths and the NDK's clang.
  `bool` is one byte in calls (`DisableRuntimeMarshalling`), as in C++.

## Not yet

Wrappers for Unity's own modules and for game structs, generic types, vendo app helpers (h3lib's
`vendo::`), inline hooks, a shared runtime for all C# mods.
