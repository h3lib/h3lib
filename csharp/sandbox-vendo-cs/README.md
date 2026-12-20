# Sandbox Vendo (C#)

[Sandbox Vendo](../../mods/sandbox-vendo) written in C# on [H3Lib](../H3Lib): a second vendo next
to the hub vendo, running in sandbox mode (free item spawner). Same logic and the same log lines
(tag `SandboxVendo`) as the C++ mod 0.2.0.

Don't install it together with the C++ Sandbox Vendo: each would add its own copy.

Status: **0.1.0** works in game (2026-12-20, XR simulator, with C++ MODR 0.2.1 and the C# test mod):
the copy appears next to the hub vendo and spawns for free, and its log is identical line for line
to the C++ 0.2.0 run.

Build: `.\build.ps1 -Ndk D:\Android\android-ndk-r30` → `build\sandboxvendocs.qmod`.
