# MODR (H3VR2)

A vendo app that lists your installed mods: name, version, author, and whether each is on.

Status: **0.2.3** (h3lib 0.1.4) is back on the home screen: 0.2.2 disabled the app's FivR component, and the vendo leaves disabled apps off its home screen. Now only that copy's `FivR.Update` is skipped (runs 41 and 43). **0.2.2** (h3lib 0.1.3) turned off FivR's slap detection in the copy: slapping the screen in 0.1.9 replaced the mod list with a high-five counter (reproduced and fixed in game, 2026-12-22). **0.2.1** works in game (tested 2026-12-20 on the XR simulator with Sandbox Vendo 0.2.0): purple MODR button with its own logo on both vendos, and the page lists every installed mod with ON/OFF, version and author. 0.2.0 was 0.1.9 moved onto h3lib with no change in behaviour; its page showed "1" because FivR's `HighFiveCounter` wrote the high-five count over the text in its `Start`. 0.2.1 (h3lib 0.1.1 `vendo::set_text_page`) disables that component. Debug switch in `<ModData>/modr.cfg`, one `key=value` per line: `step=N` stops after step N (1 copy FivR, 2 name+colour, 3 logo, 4 mod list text), `assign=0` keeps FivR's icon. The crashes in 0.1.1-0.1.8 came from passing `&obj` instead of `obj` to `il2cpp_field_set_value`; h3lib's typed fields now make that impossible. Every step logs under the tag `MODR`.

## Build

```powershell
.\build.ps1 -Ndk D:\Android\android-ndk-r30
```

The launcher logo (white "MODR" block letters) is drawn into 512x128 RGBA pixels in `draw_logo` and turned into a sprite by `h3lib::vendo::make_sprite`.

## Test

1. Install `build\modr.qmod` with the Mod Manager.
2. Start the game (headset, or `D:\germAIne\venture-xrsim-fix\run-venture-on-simulator.ps1`), go to the hub.
3. A purple MODR button should be on the vendo's home screen; open it.
4. Log:

```powershell
Select-String -Path "$env:LOCALAPPDATA\Venture\logs\runtime-com.rustltd.h3vr2.log" -Pattern "MODR"
```

| Log | Meaning |
|---|---|
| `hooked VendOS.Start` | Loaded. |
| `setup failed` + `not found` lines | A name didn't match this game version. |
| `hiding FivR child '...'` | The FivR visuals it hid (useful for the next version's layout). |
| `MODR added to VendOS ...` | App built; should be on the home screen. |
| `... threw: ...` | A Unity call failed; the message says which. |

## How it works

Just before each VendOS starts (same `VendOS.Start` hook as Sandbox Vendo; the two chain fine), it
takes the `h3lib::vendo` steps one by one:

1. `copy_fivr`: copy the FivR app with `Object.Instantiate(fivr, parent, false)`, right after FivR, named `MODR`.
2. `set_name_color`: `_appName` = MODR, `_appColor` = purple. The FivR component stays.
3. `make_sprite` + `set_icon`: the MODR logo as `_appIcon`.
4. `set_text_page`: hide the `Image` child, reuse `Text (TMP)` for the mod list.

VendOS's own Start then finds it like any other app.

The list comes from `/sdcard/ModData/com.rustltd.h3vr2/Mods/*/mod.json` (where the Mod Manager keeps
manifests) and the `.so` files in `Modloader/early_mods` and `Modloader/mods`. It's read once, when the vendo starts.

## Likely first-run problems

- **No button:** VendOS may only list apps that unlock for the hub; check `App.get_Unlocked` behaviour.
- **Empty or see-through screen:** FivR's background was one of the hidden children; unhide that one.
- **Text too big/small:** font size comes from another vendo text; adjust in `add_modr`.
