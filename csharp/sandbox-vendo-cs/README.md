# Sandbox Vendo (C#)

[Sandbox Vendo](../../mods/sandbox-vendo) written in C# on [H3Lib](../H3Lib): a second vendo next
to the hub vendo, running in sandbox mode (free item spawner). Same logic and the same log lines
(tag `SandboxVendo`) as the C++ mod 0.2.0.

Don't install it together with the C++ Sandbox Vendo: each would add its own copy.

Status (2026-12-20, XR simulator, with C++ MODR 0.2.1 and the C# test mod):
- **0.3.1** doesn't copy the settings panel in the first room of a new save, which has no FivR app. Tested on the simulator
  in that room and in the hub, 2026-12-27.
- **0.3.0** uses H3Lib's generated Unity wrappers (`H3Game.UnityEngine.Object`, `Transform`) for
  `Instantiate`, `Destroy` and `transform` instead of the removed hand-written classes. Log
  identical to the C++ 0.2.0 run in game (runs 25 and 26, 2026-12-22); not looked at in the hub yet.
- **0.2.0** uses H3Lib's generated wrappers (`H3Game.Footlong.VendOS.VendOS`, `Vendo`). In game its
  log is identical line for line to the C++ 0.2.0 run, no errors; not looked at in the hub yet.
- **0.1.0**, on hand-written wrappers: the copy appears next to the hub vendo and spawns for free
  (screenshot), and its log is identical line for line to the C++ 0.2.0 run.

Build: `.\build.ps1 -Ndk D:\Android\android-ndk-r30` → `build\sandboxvendocs.qmod`.
