# Hello C# (H3VR2)

Test mod for [H3Lib](../H3Lib), the C# side of h3lib. It changes nothing in the game; it logs under
the tag `HelloCs`.

Build: `.\build.ps1 -Ndk D:\Android\android-ndk-r30` → `build\hellocs.qmod`.

| Log | Meaning |
|---|---|
| `setup hellocs 0.3.0 (H3Lib 0.2.0, .NET 10...)` | The loader called into C# and the .NET runtime started. |
| `hooked Footlong.VendOS.VendOS::Start()` | il2cpp found through the wrappers, hook installed. |
| `VendOS.Start #1 on ... (managed thread N), at (x, y, z)` | The hook ran on Unity's main thread and read the vendo's position through the wrappers. |
| `GC.Collect ok, gen0 count ...` | A full .NET garbage collection inside the game. |
| `after Start: hub=True sandbox=False, vendo pooper Footlong.ResourcePooper@0x..., shelf extended False` | The original ran; the hook read the vendo's mode and two generated properties (an object and a bool) afterwards. |

Status: all of these seen in game on 2026-12-20 (XR simulator), alongside the C# Sandbox Vendo and
C++ MODR. 0.3.0 uses the generated wrappers; 0.1.0 was the raw NativeAOT proof without H3Lib.
