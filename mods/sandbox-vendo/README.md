# Sandbox Vendo (H3VR2)

Adds a second vendo in the hub, next to the normal one, running in sandbox mode (the free item spawner).
The hub vendo stays as it is.

Status: **0.2.2** no longer copies the settings panel in the first room of a new save (that room and the hub tested on the
simulator, 2026-12-27; not tried in the headset). **0.2.0** is 0.1.3 (which works in game) moved onto h3lib, with no change in behaviour; not tested in game yet. It logs every step under `SandboxVendo`.

## Build

```powershell
.\build.ps1 -Ndk D:\Android\android-ndk-r30
```

## Test

1. Drag `build\sandboxvendo.qmod` onto the Mod Manager's Mods page.
2. Start the game from Venture, go to the hub, look to the right of the hub vendo.
3. Read the log:

```powershell
Select-String -Path "$env:LOCALAPPDATA\Venture\logs\runtime-com.rustltd.h3vr2.log" -Pattern SandboxVendo
```

### Reading the log

| Line | Meaning |
|---|---|
| `hooked VendOS.Start` | Mod loaded and hook is in. |
| `setup failed, mod inactive` (with `not found` lines before it) | A class or method name didn't match; mod does nothing. |
| `VendOS.Start ... hub=1 sandbox=0` | The hub vendo started. **If this never shows, the hook doesn't catch Start** and we need an inline hook. |
| `copied vendo: (...) -> (...)` | The copy was made; the numbers are where it was put. |
| `no FivR app, so not a real vendo; not copying it` | The settings panel in the first room of a new save, which is a vendo in hub mode too. |
| `copy shares the original VendOS` | The vendo's screen isn't part of the machine's object, so the copy is a body without its own computer. Needs a different approach. |
| `VendOS.Start ... ` a second time, then `copy started, switched to sandbox (hub=0 sandbox=1)` | The copy is in sandbox mode. |

### Things that may go wrong

- **The copy is in a wall or floating:** change `kOffsetRight` / `kOffsetForward` / `kOffsetUp` at the top of
  `src/main.cpp` and rebuild.
- **The copy shows hub apps, not the item spawner:** something resets the mode after Start (probably
  `VendOS.Initialize`). Next step would be to hook that too.
- **Spawning still costs resources:** sandbox mode may not be what makes it free; check `get_UseResources`.
- **Save data:** both vendos may write to the same VendOS save. Watch for the hub vendo's upgrades/currency
  changing. If they do, remove the mod and tell me.

## How it works

See `src/main.cpp`. In short: it hooks `VendOS.Start` with `h3lib::hook` (MethodInfo pointer swap). Before
each vendo starts it copies its `Footlong.Vendo` with `Object.Instantiate` and moves the copy; the copy is
kept only if the original turns out to be the hub vendo. One without the FivR app is not copied: that is the
settings panel in the first room of a new save. When the copy's VendOS starts it sets
`InHubMode=false`, `InSandboxMode=true`.
