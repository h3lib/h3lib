# Hello C# (H3VR2), NativeAOT test

Tests whether H3VR2 mods can be written in C#. The C# is compiled ahead of time with .NET NativeAOT
into an arm64 Android `.so` that exports `setup`/`load`/`late_load` like a C++ mod, so H3MP2's
loader should load it like any other. The mod hosts no runtime and does no JIT; the `.so` needs only
libc, libm and libdl.

It changes nothing in the game. It only logs, under the tag `HelloCs`.

## Build

Needs the .NET 10 SDK (here at `D:\dotnet`, installed per-user with `dotnet-install.ps1`) and the NDK.
The NativeAOT packages come from nuget.org (`csharp\nuget.config`) on the first build.

```powershell
.\build.ps1 -Ndk D:\Android\android-ndk-r30      # -> build\hellocs.qmod
```

.NET doesn't support NativeAOT cross-OS builds (Windows to Android), so `HelloCs.csproj` does it
by hand. It sets `DisableUnsupportedError`, points ILC at the `Microsoft.NETCore.App.Runtime.NativeAOT.linux-bionic-arm64`
pack (the SDK would otherwise pick the plain linux-arm64 one), and lets the NDK's `clang`/`lld` do
the linking. `build.ps1` puts the NDK on PATH, strips the result and packs the qmod.

## Venture's libc gaps

Venture's emulated libc doesn't implement every bionic function. The .NET runtime calls
`__sched_cpualloc` while it starts (to count CPUs), and Venture kills the game with SIGSYS inside
`setup()`. `native/venture_shim.c` defines `__sched_cpualloc`/`__sched_cpufree`/`__sched_cpucount`
inside the `.so` (hidden, linked through `<NativeLibrary>`), so the runtime never asks Venture for
them. If another one turns up, the log names it: `[hle] unimplemented libc.so!<name>`. Add it to the shim.

## Status (2026-12-20, simulator runs with no input)

- Works: the loader loads it, the .NET 10 runtime starts in `setup`, C# calls il2cpp and finds
  `Footlong.VendOS.VendOS`, the `VendOS.Start` hook is installed, `late_load` runs. Sandbox Vendo,
  MODR and H3MP2 load alongside it as usual.
- Not seen yet: the hook running and the GC test. Both happen in the hub, and an unattended run
  stops at the start screen (see `tools/test-autohub`). Needs one run with someone pressing Play.

## Test

Install `build\hellocs.qmod`, start the game, go to the hub, then:

```powershell
Select-String -Path "$env:LOCALAPPDATA\Venture\logs\runtime-com.rustltd.h3vr2.log" -Pattern HelloCs
```

| Log | Meaning |
|---|---|
| `setup: C# NativeAOT mod hellocs 0.1.0 running, .NET 10..., Arm64` | The loader called into C# and the .NET runtime started. |
| `found Footlong.VendOS.VendOS at 0x...` | C# called il2cpp through dlsym'd function pointers. |
| `load: hooked VendOS.Start` | MethodInfo hook installed from C#. |
| `VendOS.Start #1 on ... (managed thread N)` | Our C# hook ran on Unity's main thread, then called the original. |
| `GC.Collect ok, gen0 count ...` | A full garbage collection survived inside the game (under Venture too). |
| nothing at all | The loader didn't load it, or it crashed in `setup`; check the log around `hellocs` and for a tombstone. |

If all of these show up, C# mods are viable: the next step is a C# version of h3lib's API.
