# TWEAKR

A vendo app that changes the settings files (`<ModData>/*.cfg`) of your other mods, each on its own page.
Written in C# on [H3Lib](../H3Lib)'s `VendoApp`.

Build: `.\build.ps1 -Ndk D:\Android\android-ndk-r30` → `build\tweakr.qmod`.

It works with any mod whose file has `key=value` lines. The control comes from the value and the comment
after it:

| Line | Control |
|---|---|
| `any_clip=1`, `on`, `true`, `yes` | On/off button |
| `recoil_scale=100   # percent (0-300)` | Slider over the range |
| `rpm=0   # 0 = no limit, else (120-1200)` | The same, with 0 as an extra stop |
| `snap=2   # 2 = all, 1 = some, 0 = none` | A choice |
| `log_hits=20` | - and + |
| `name=Tom` | None: there is no keyboard. The value isn't shown either, as it may be private |

Only the value is replaced; comments, spacing and line ends stay as they were. The comments are shown as
descriptions, in the language they were written in; a switch on the first page hides them.

Changes are saved at once. Whether a mod notices without a restart is up to the mod: Cursed does, within a
second or two, and so do C# mods that read their settings through `Config.Shared`.

Limits: files are looked for when the vendo starts; a number that only happens to be 0 or 1 gets an on/off
button.

Status: **0.1.0**, 2026-12-22, XR simulator: changed Cursed's settings on both the hub vendo and Sandbox
Vendo's copy, and Cursed applied them in the running game (runs 50, 51, 53). `tools/check-config` checks the
file handling on the PC. Simulated clicks only; not tried by hand or on a Quest.
