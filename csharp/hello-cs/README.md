# Hello C# (H3VR2)

Test mod for [H3Lib](../H3Lib), the C# side of h3lib. It adds a HELLO app to each vendo and logs under
the tag `HelloCs`.

Build: `.\build.ps1 -Ndk D:\Android\android-ndk-r30` → `build\hellocs.qmod`.

| Log | Meaning |
|---|---|
| `setup hellocs 0.8.0 (H3Lib 0.6.0, .NET 10...)` | The loader called into C# and the .NET runtime started. |
| `hooked Footlong.VendOS.VendOS::Start()` | il2cpp found through the wrappers, hook installed. |
| `VendOS.Start #1 on ... (managed thread N), at (x, y, z)` | The hook ran on Unity's main thread and read the vendo's position through the wrappers. |
| `GC.Collect ok, gen0 count ...` | A full .NET garbage collection inside the game. |
| `unity Camera: ...`, `unity Physics: ...` and ten more | Values read through the generated Unity wrappers, and a new GameObject made, moved and destroyed. `unity X FAILED` if one throws. |
| `unity ref struct (Raycast): ... OK` and seven more | Game structs and by-ref parameters: each reads a value two ways and compares. |
| `unity GcHandle, held and freed: ... OK` | A GC handle keeps its object and can be freed. |
| `after Start: hub=True sandbox=False, vendo pooper Footlong.ResourcePooper@0x..., shelf extended False` | The original ran; the hook read the vendo's mode and two generated properties (an object and a bool) afterwards. |
| `slap MODR: ...`, `slap HELLO: ...`, `slap FivR: ...`, `slap test done` | Checks that each app is on the home screen, opens it, high-fives it and logs the page before and after. Only FivR's own page may change. |
| `app HELLO: ...`, `app MODR: ...`, `app MODR \| ...` | What each app holds, read back from the game, and its page line by line; logged for C++ and C# MODR alike, so the two can be compared. |

Status: all of these seen in game on 2026-12-22 (XR simulator), alongside the C# Sandbox Vendo and
C++ MODR. 0.3.0 uses the generated wrappers; 0.1.0 was the raw NativeAOT proof without H3Lib.
