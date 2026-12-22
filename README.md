# h3lib

A small native C++ library for H3VR2 mods (Quest/Android, Unity 6 il2cpp, game version 20261210B),
plus two mods built on it. Mods can also be written in C#: see [csharp/H3Lib](csharp/H3Lib).

Mods are Scotland2-style `.qmod` files: a zip of `mod.json` and an arm64 `.so` exporting
`setup(CModInfo*)`, `load()` and `late_load()`, loaded from `early_mods` by H3MP2's loader. h3lib is
compiled **into** each mod (headers + sources, no shared `.so`), because it isn't known yet whether
that loader handles `libs/`. Each mod keeps its own private copy; only `setup`/`load`/`late_load`
are exported.

```
h3lib/            the library: include/h3lib/*.hpp, src/*.cpp, build.ps1, build-mod.ps1
mods/sandbox-vendo  a second hub vendo in sandbox mode
mods/modr           MODR, a vendo app listing installed mods
csharp/H3Lib        the C# library (NativeAOT): H3Lib.targets, build-mod.ps1, src/
csharp/hello-cs     C# test mod
csharp/sandbox-vendo-cs  Sandbox Vendo in C#
csharp/h3dump       tool mod: dumps the game's types for tools/gen_wrappers.py
tools/gen_wrappers.py  generates H3Lib's typed C# wrappers (csharp/H3Lib/generated)
tools/dump_metadata.py  global-metadata v39 dumper (class -> fields / methods)
tools/run-sim-test.ps1  runs the game on Meta XR Simulator with test mods, logging to a file
```

## Build

Needs the Android NDK (r30 tested).

```powershell
.\h3lib\build.ps1 -Ndk D:\Android\android-ndk-r30            # library alone, as a check
.\mods\modr\build.ps1 -Ndk D:\Android\android-ndk-r30        # -> mods\modr\build\modr.qmod
```

A new mod is a folder with `mod.json`, `src/*.cpp` and a two-line `build.ps1` that calls
`h3lib\build-mod.ps1` (copy one from `mods/`). Flags: `--target=aarch64-linux-android29 -std=c++20
-O2 -fvisibility=hidden -static-libstdc++ -Wl,--exclude-libs,ALL`, linked with `-llog -ldl`.

## A minimal mod

```cpp
#include "h3lib/h3lib.hpp"
using namespace h3lib;
using namespace h3lib::il2cpp;

H3LIB_MOD("mymod", "0.1.0", "MyMod")   // id, version, log tag; defines setup()

void (*orig_start)(void*, const MethodInfo*);
void my_start(void* self, const MethodInfo* m) {
    LOGI("VendOS %p starting", self);
    orig_start(self, m);
}

H3LIB_EXPORT void load() {
    if (!il2cpp::init()) return;
    Il2CppClass* vendos = find_class("Footlong.VendOS", "VendOS");
    if (hook(find_method(vendos, "Start", {}), my_start, orig_start)) LOGI("hooked");
}
H3LIB_EXPORT void late_load() {}
```

## API (0.1)

All in namespace `h3lib`; `#include "h3lib/h3lib.hpp"` for everything.

### `il2cpp.hpp`: lookup, fields, calls

| | |
|---|---|
| `il2cpp::init()` | dlsym every export used from the loaded `libil2cpp.so`; logs each missing one. Call first, from `load()`. Raw exports are in `il2cpp::api::` (`api::object_new`, ...). |
| `find_class(ns, name)` | Searches all assemblies. Logs if missing. |
| `find_method(klass, name, {param types})` | Non-generic method declared on `klass` (not parents) with **exactly** these parameter types, as il2cpp names them: `"System.Int32"`, `"System.Boolean"`, `"System.Single"`, `"System.String"`, `"System.Type"`, `"UnityEngine.Vector3"`, `"UnityEngine.Color32[]"`, `"TMPro.TextAlignmentOptions"`. `{}` = no parameters. On failure it logs every overload with that name (generic ones marked) and returns null. |
| `find_field<T>(klass, name)` → `Field<T>` | Typed field. `f.get(obj)`, `f.set(obj, value)`, `f.offset()`, `if (!f)`. |
| `invoke<R>(m, self, args...)` | Through `il2cpp_runtime_invoke`. `self` null for static. Returns `std::optional<R>` (`bool` for `void`): a C# exception is logged with `il2cpp_format_exception` and gives `nullopt`/`false`. Value returns are unboxed. Checks the argument count. |
| `call<R>(m, self, args...)` | `invoke` with `R{}` (null / 0) on failure. |
| `direct<R>(m, self, args...)`, `direct_static<R>(m, args...)` | Fast path straight through `methodPointer`: no boxing, no exception catching. |
| `type_of(klass)` | The `System.Type` object (for `GetComponent(Type)`). |
| `str("utf8")`, `to_std(Il2CppString*)` | Strings both ways. |
| `array_data<T>(Il2CppArray*)` | Element data of a managed array. |
| `describe(m)` | `"Ns.Class::Name(A, B)"` for logs. |

### `hook.hpp`

`hook(method, replacement, orig)` swaps `MethodInfo->methodPointer`, and `virtualMethodPointer`
when it is equal (non-virtual methods). `orig` is written before the swap goes live. Signatures are
the compiled il2cpp ones: `(self, args..., const MethodInfo*)`; static methods have no `self`.

### `gc.hpp`

`GcHandle h(obj)`: RAII strong handle (`il2cpp_gchandle_new`/`free`), move-only, `h.get()`. Freeing one crashed before h3lib 0.1.2 (handles are
pointers in Unity 6, and were cut to 32 bits).
`keep_forever(obj)` takes a handle that is never freed, for objects handed to the game for good.

### `mod.hpp`, `log.hpp`, `config.hpp`

- `H3LIB_MOD(id, version, tag)` defines `setup()` and the log tag; `H3LIB_EXPORT` for `load`/`late_load`.
- `LOGI/LOGW/LOGE(fmt, ...)`: `__android_log_print` under the mod's tag. Library messages use it too.
  (Define `H3LIB_NO_SHORT_LOG` to keep only the `H3LIB_LOG*` names.)
- `mod_data()` = `/sdcard/ModData/com.rustltd.h3vr2`, `mod_data("x.cfg")`, `read_file(path)`.
- `Config::load(path)`: `key=value` per line, `#`/`;` comment lines; `get`, `get_int`, `get_float`,
  `get_bool`, `has`. A missing file is an empty config.

### `vendo.hpp`: vendo apps

`vendo::init()` once in `load()`, then from a `VendOS.Start` hook, **before** calling orig:

```cpp
static std::vector<Color32> px(256 * 64);   // RGBA, bottom row first
// ... draw ...
Il2CppObject* logo = vendo::make_sprite(256, 64, px.data());
vendo::add_app(self, {"MYAPP", Color{0.2f, 0.6f, 0.3f, 1}, logo, "<b>Hello</b>"});
```

`add_app` copies the FivR app with `Object.Instantiate(Object, Transform, Boolean)` under its parent,
right after it; sets `_appName`/`_appColor`/`_appIcon`; hides the view's `Image` child and reuses its
`Text (TMP)` for the page (white, top-left, 5% margin, font size of the vendo's first text). It does
nothing if an app of that name exists. The steps are also public (`app_container`, `has_app`,
`copy_fivr`, `set_name_color`, `get_icon`, `set_icon`, `set_text_page`) for mods that stop or log in
between, as MODR does. `make_sprite` builds a Texture2D RGBA32 with mipmaps, `SetPixels32`,
`Apply(true, true)` and `Sprite.Create(Texture2D, Rect, Vector2)`.

## il2cpp gotchas (each one cost a crash or several)

- **`load()` runs on a thread il2cpp's GC doesn't know** (the process's main thread, not Unity's).
  Finding classes and installing hooks is fine; allocating enough game memory there to start a
  collection aborts the game ("Collecting from unknown thread"). Do heavy work in a hook on
  something Unity calls (an `Update`), the first time it runs.
- **`il2cpp_class_from_type` aborts on by-ref and pointer types.** Check `il2cpp_type_is_byref` and
  the type kind first.

1. **Reference vs value in `il2cpp_field_set_value` and `runtime_invoke` args.** A reference type
   (object, string, array) is passed as the object pointer itself; a value type (int, bool, float,
   enum, Vector3, Color) as a pointer to the value. Passing `&obj` for an object stores a stack
   address in the field; MODR 0.1.1-0.1.8 crashed eight times on that. h3lib picks the form from the
   C++ type (any pointer = reference) and refuses pointer-to-pointer at compile time, so pass the
   value itself: `Field<Il2CppObject*>::set(obj, sprite)`, `Field<Color>::set(obj, purple)`. A
   `System.IntPtr` field is a value type: use `Field<il2cpp::IntPtr>`.
2. **Pass exact argument types.** `invoke`/`direct` take the C++ types you give them: `6.0f` for a
   `float`, an `int` for an enum, `true` for a `bool`. An `int` where a `float` is expected is
   silently wrong.
3. **Keep objects you create alive.** Native pointers don't keep anything alive; use `GcHandle` or
   `keep_forever` (MODR 0.1.3 found a TextAsset where its Texture2D had been).
4. **Overloads and generics.** `il2cpp_class_get_method_from_name` matches on name and count
   only and may hit a generic `Instantiate<T>`; `find_method` always matches the full parameter list
   and skips generic methods.
5. **Hooks chain, never unhook.** Several mods can hook the same method because each saves the
   pointer it found as orig. Restoring your saved pointer would cut out any mod hooked after you.
   Pointer-swap hooks don't catch calls that compiled code makes directly (inline hooks would, and
   do work under Venture, but aren't in 0.1).
6. **Vendo apps.** Copy FivR *before* `VendOS.Start` runs; copying after gives duplicated, broken
   buttons. Don't swap the App component or add UI to the copy (that crashed VendOS.Start). App
   icons must be RGBA32 with mipmaps and no CPU copy: a readable single-mip texture from `LoadImage`
   crashed Unity.
7. **Class lookup is per declaring class.** `find_method` only sees methods declared on that class:
   `get_transform` is on `UnityEngine.Component`, `get_name` on `UnityEngine.Object`.

## Not in 0.1

Inline hooks, custom C# types, wrist UI, touch input, a shared `libh3lib.so`.

## Licence

MIT, see `LICENSE`.
