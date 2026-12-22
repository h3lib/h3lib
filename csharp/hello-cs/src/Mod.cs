using System;
using System.Runtime.InteropServices;
using H3Lib;
using H3Game.TMPro;
using FivR = H3Game.Footlong.VendOS.FivR.FivR;
using App = H3Game.Footlong.VendOS.App;
using VendOS = H3Game.Footlong.VendOS.VendOS;
using UnityEngine = H3Game.UnityEngine;

namespace HelloCs;

// Test mod for H3Lib's C# side. Adds one app, HELLO, to each vendo; otherwise only logs, under "HelloCs":
//   setup        -> H3Lib started the mod (logged by ModHost)
//   load         -> VendOS.Start hooked through the typed wrapper
//   VendOS.Start -> the hook runs on Unity's main thread, reads the vendo's state and position
//                   through the wrappers, forces a garbage collection once, then calls the original
//   unity ...    -> once: values read through the generated wrappers of several Unity modules
//   app ...      -> after each Start: what the vendo's HELLO app and MODR's (C++ or C#) hold
public sealed unsafe class HelloMod : Mod
{
    static delegate* unmanaged<nint, nint, void> origStart;
    static int startCalls;
    static nint firstVendOS;

    protected override void OnLoad()
    {
        Hook.Install(VendOS.Methods.Start,
            (delegate* unmanaged<nint, nint, void>)&StartHook, o => origStart = (delegate* unmanaged<nint, nint, void>)o);
        Hook.Install(H3Game.Footlong.Player.Methods.Update,
            (delegate* unmanaged<nint, nint, void>)&PlayerUpdateHook, o => origPlayerUpdate = (delegate* unmanaged<nint, nint, void>)o);
        Hook.Install(FivR.Methods.Update,
            (delegate* unmanaged<nint, nint, void>)&FivRUpdateHook, o => origFivRUpdate = (delegate* unmanaged<nint, nint, void>)o);
        Log.Info($"hooked {VendOS.Methods.Start}");
    }

    protected override void OnLateLoad() => Log.Info("late_load");

    // Each check on its own, so one failure is logged and the rest still run.
    static void Check(string what, Func<string?> read)
    {
        try { Log.Info($"unity {what}: {read() ?? "null"}"); }
        catch (Exception e) { Log.Error($"unity {what} FAILED", e); }
    }

    static nint FindFirst(Il2CppClass type)
    {
        nint found = UnityEngine.Object.FindObjectsOfType(type.TypeObject, false);
        return found == 0 || Il2Cpp.ArrayLength(found) == 0 ? 0 : Il2Cpp.ArrayData<nint>(found)[0];
    }

    static void CheckUnity(VendOS vendos)
    {
        Check("Application", () => $"Unity {UnityEngine.Application.unityVersion}, game {UnityEngine.Application.version}");
        Check("Time", () => $"frame {UnityEngine.Time.frameCount}, timeScale {UnityEngine.Time.timeScale}");
        Check("Camera", () => UnityEngine.Camera.main is { } c ? $"{c.name}, fov {c.fieldOfView}, at {c.transform?.position}" : null);
        Check("Physics", () => $"gravity {UnityEngine.Physics.gravity}");
        Check("Rigidbody", () => UnityEngine.Rigidbody.From(FindFirst(UnityEngine.Rigidbody.GameClass)) is { } b ? $"{b.name}, mass {b.mass}, kinematic {b.isKinematic}" : null);
        Check("Collider", () => UnityEngine.Collider.From(FindFirst(UnityEngine.Collider.GameClass)) is { } c ? $"{c.name}, trigger {c.isTrigger}" : null);
        Check("Renderer", () => UnityEngine.Renderer.From(FindFirst(UnityEngine.Renderer.GameClass)) is { } x ? $"{x.name}, material {x.sharedMaterial?.name}, shader {x.sharedMaterial?.shader?.name}" : null);
        Check("Canvas", () => UnityEngine.Canvas.From(FindFirst(UnityEngine.Canvas.GameClass)) is { } c ? $"{c.name}, {c.renderMode}" : null);
        Check("UI.Image", () => UnityEngine.UI.Image.From(FindFirst(UnityEngine.UI.Image.GameClass)) is { } i ? $"{i.name}, color {i.color}, {i.type}" : null);
        Check("Animator", () => UnityEngine.Animator.From(FindFirst(UnityEngine.Animator.GameClass)) is { } a ? $"{a.name}, isHuman {a.isHuman}" : null);
        Check("InputSystem", () => $"keyboard {UnityEngine.InputSystem.Keyboard.current?.name ?? "none"}");
        // Writing: a new object, renamed, moved, parented, then destroyed. Nothing of the game's changes.
        Check("GameObject", () =>
        {
            nint raw = UnityEngine.GameObject.GameClass.New();
            var go = new UnityEngine.GameObject(raw);
            UnityEngine.GameObject.GameClass.Method(".ctor").CallVoid(raw);
            go.name = "H3LibCheck";
            go.transform!.position = new H3Lib.Unity.Vector3(1, 2, 3);
            string result = $"{go.name} at {go.transform.position}, active {go.activeSelf}";
            go.SetActive(false);
            result += $", then {go.activeSelf}";
            UnityEngine.Object.Destroy(go);
            return result;
        });
    }

    static string F(float v) => v.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

    // Game structs and by-ref parameters. Each check compares two ways of getting the same value.
    static void CheckStructs(VendOS vendos)
    {
        var up = new H3Lib.Unity.Vector3(0, 1, 0);
        H3Lib.Unity.Vector3 head = UnityEngine.Camera.main!.transform!.position;

        Check("GcHandle, held and freed", () =>
        {
            nint obj = Il2Cpp.String("held");
            var handle = new GcHandle(obj);
            bool held = handle.Target == obj;
            handle.Dispose();
            return $"held {held}, after freeing {handle.Target} {Ok(held && handle.Target == 0)}";
        });
        Check("ref struct (Raycast)", () =>
        {
            UnityEngine.RaycastHit hit = default;
            bool b = UnityEngine.Physics.Raycast(head, -up, ref hit);
            float expect = (head - hit.point).magnitude;
            return $"hit {b}, '{hit.collider?.name}', point {hit.point}, normal {hit.normal}, distance {F(hit.distance)} (from the points {F(expect)}) {Ok(b && MathF.Abs(hit.m_Distance - expect) < 0.01f)}";
        });
        Check("struct argument (Ray)", () =>
        {
            var ray = new UnityEngine.Ray { m_Origin = head, m_Direction = -up };
            UnityEngine.RaycastHit a = default, b = default;
            UnityEngine.Physics.Raycast(ray, ref a);
            UnityEngine.Physics.Raycast(head, -up, ref b);
            return $"{a.point} and {b.point} {Ok(a.point == b.point)}";
        });
        Check("ref object (TryGetComponent)", () =>
        {
            UnityEngine.Component? c = null;
            bool b = vendos.Vendo!.TryGetComponent(UnityEngine.Transform.GameClass.TypeObject, ref c);
            return $"{b}, {c} {Ok(b && c == vendos.Vendo.transform)}";
        });
        Check("ref values (GetPositionAndRotation)", () =>
        {
            H3Lib.Unity.Vector3 p = default;
            H3Lib.Unity.Quaternion q = default;
            UnityEngine.Transform t = vendos.Vendo!.transform!;
            t.GetPositionAndRotation(ref p, ref q);
            return $"{p}, w {F(q.w)} {Ok(p == t.position && q.w == t.rotation.w)}";
        });
        Check("ref string (TryParseRef)", () =>
        {
            string module = "", path = "";
            bool b = H3Game.Footlong.Content.ReferenceUtils.TryParseRef("extref://footlong.base/SceneDef_Hub", ref module, ref path);
            return $"{b}, '{module}' '{path}' {Ok(b && module == "footlong.base" && path == "SceneDef_Hub")}";
        });
        Check("struct return (Matrix4x4)", () =>
        {
            UnityEngine.Transform t = vendos.Vendo!.transform!;
            UnityEngine.Matrix4x4 m = t.localToWorldMatrix;
            var p = new H3Lib.Unity.Vector3(m.m03, m.m13, m.m23);
            return $"column 3 {p}, m33 {F(m.m33)} {Ok((p - t.position).magnitude < 0.01f && m.m33 == 1)}";
        });
        Check("struct method changing it (Bounds)", () =>
        {
            var b = new UnityEngine.Bounds { m_Center = default, m_Extents = new(1, 1, 1) };
            b.Encapsulate(new H3Lib.Unity.Vector3(5, 0, 0));
            return $"center {b.m_Center}, extents {b.m_Extents} {Ok(b.m_Center.x == 2 && b.m_Extents.x == 3)}";
        });
        Check("struct field, written and restored (BoolTimer)", () =>
        {
            H3Game.Footlong.Vendo v = vendos.Vendo!;
            H3Game.Footlong.BoolTimer old = v.soundCooldown, t = old;
            bool before = v._chipSocketLocked;   // the byte just before the timer in the object
            t.resetTime = 123.5f;
            v.soundCooldown = t;
            float read = v.soundCooldown.resetTime;
            bool rest = v._chipSocketLocked == before;
            v.soundCooldown = old;
            return $"{F(read)}, then {F(v.soundCooldown.resetTime)} {Ok(read == 123.5f && v.soundCooldown.resetTime == old.resetTime && rest)}";
        });
    }

    static string Ok(bool ok) => ok ? "OK" : throw new Exception("values differ");

    static void LogApp(VendOS vendos, string name)
    {
        if (VendoApps.Find(vendos._appContainer!, name) is not { } view) return;
        var app = App.From(view.GetComponentInChildren(App.GameClass.TypeObject, true))!;
        var text = TMP_Text.From(view.GetComponentInChildren(TMP_Text.GameClass.TypeObject, true));
        var rect = new UnityEngine.RectTransform(text!.transform!);
        H3Lib.Unity.Color c = app._appColor;
        Log.Info($"app {name}: name '{app._appName}', color {F(c.r)} {F(c.g)} {F(c.b)} {F(c.a)}, icon '{app._appIcon?.name}', " +
                 $"sibling {view.GetSiblingIndex()}, anchors {rect.anchorMin}-{rect.anchorMax}, offsets {rect.offsetMin} {rect.offsetMax}, " +
                 $"font {F(text.fontSize)}, {text.alignment}, image shown {VendoApps.Find(view, "Image")?.gameObject?.activeSelf}");
        foreach (string line in text.text.Split('\n')) Log.Info($"app {name} | {line}");
    }

    // --- slap test: opens an app, high-fives it, and logs its page before and after ------------------
    // FivR itself goes last, to show that the test does count high-fives.

    static readonly string[] slapApps = ["MODR", "HELLO", "FivR"];
    static delegate* unmanaged<nint, nint, void> origPlayerUpdate, origFivRUpdate;
    static nint slapVendOS, slapping;
    static int slapFrame, slapUpdates;

    [UnmanagedCallersOnly]
    static void FivRUpdateHook(nint self, nint method)
    {
        if (self == slapping) slapUpdates++;
        origFivRUpdate(self, method);
    }

    [UnmanagedCallersOnly]
    static void PlayerUpdateHook(nint self, nint method)
    {
        origPlayerUpdate(self, method);
        if (slapVendOS == 0) return;
        try
        {
            SlapStep(slapFrame++);
        }
        catch (Exception e)
        {
            Log.Error("slap test", e);
            slapVendOS = 0;
        }
    }

    static void SlapStep(int frame)
    {
        const int Wait = 60, PerApp = 120;   // frames
        int index = frame / PerApp - 1, at = frame % PerApp;
        if (index < 0) return;               // let the vendo settle first
        if (index >= slapApps.Length)
        {
            slapVendOS = 0;
            Log.Info("slap test done");
            return;
        }
        string name = slapApps[index];
        if (at == 0)
        {
            slapping = 0;
            slapUpdates = 0;
            UnityEngine.Transform container = new VendOS(slapVendOS)._appContainer!;
            UnityEngine.Component? c = name == "FivR"
                ? container.GetComponentInChildren(FivR.GameClass.TypeObject, true)
                : VendoApps.Find(container, name)?.GetComponentInChildren(FivR.GameClass.TypeObject, true);
            if (c == null) { Log.Info($"slap {name}: no such app"); return; }
            slapping = c;
            // What the vendo's own buttons do.
            new VendOS(slapVendOS).NavigateAppState(new App(slapping), 0);
        }
        if (slapping == 0) return;
        var app = new FivR(slapping);
        if (at == Wait)
        {
            Log.Info($"slap {name}: on the home screen {OnHomeScreen(slapping)}, open {app.IsCurrentApp}, visible {F(app._retainedView?.alpha ?? -1)}, enabled {app.enabled}, hand checks {slapUpdates} in {Wait} frames, page '{Page(app)}'");
            app.DoHighFive(true);
        }
        if (at == PerApp - 1) Log.Info($"slap {name}: after a high-five, page '{Page(app)}'");
    }

    static bool OnHomeScreen(nint app)
    {
        Il2CppClass launcher = H3Game.Footlong.VendOS.Home.AppLauncher.GameClass;
        nint found = new VendOS(slapVendOS)._appContainer!.gameObject!.GetComponentsInternal(launcher.TypeObject, true, true, true, false, 0);
        for (int i = 0; i < Il2Cpp.ArrayLength(found); i++)
            if (new H3Game.Footlong.VendOS.Home.AppLauncher(Il2Cpp.ArrayData<nint>(found)[i])._app == new App(app)) return true;
        return false;
    }

    static string Page(App app)
    {
        string text = TMP_Text.From(app.GetComponentInChildren(TMP_Text.GameClass.TypeObject, true))!.text;
        return text.Split('\n')[0];
    }

    [UnmanagedCallersOnly]
    static void StartHook(nint self, nint method)
    {
        try
        {
            int n = ++startCalls;
            var vendos = new VendOS(self);
            Log.Info($"VendOS.Start #{n} on {self:x} (managed thread {Environment.CurrentManagedThreadId}), " +
                     $"at {vendos.Vendo?.transform?.position}; GC gen0 count {GC.CollectionCount(0)}");
            if (n == 1)
            {
                var junk = new object[10000];
                for (int i = 0; i < junk.Length; i++) junk[i] = new byte[64];
                GC.Collect();
                Log.Info($"GC.Collect ok, gen0 count {GC.CollectionCount(0)}");
                CheckUnity(vendos);
                CheckStructs(vendos);
                firstVendOS = self;
            }
            else if (firstVendOS != 0)
            {
                // Frames later: nothing must have written over the pages since.
                Log.Info("first vendo's apps again");
                LogApp(new VendOS(firstVendOS), "HELLO");
                LogApp(new VendOS(firstVendOS), "MODR");
                slapVendOS = firstVendOS;
                firstVendOS = 0;
            }
            VendoApps.Add(vendos, new AppSpec("HELLO", new H3Lib.Unity.Color(0.2f, 0.6f, 0.3f), null, "Hello from <b>C#</b>"));
        }
        catch (Exception e)
        {
            Log.Error("StartHook", e);
        }

        origStart(self, method);

        try
        {
            var vendos = new VendOS(self);
            Log.Info($"after Start: hub={vendos.InHubMode} sandbox={vendos.InSandboxMode}, " +
                     $"vendo pooper {vendos.Vendo?.Pooper}, shelf extended {vendos.Vendo?.SpawnShelfExtended}");
            LogApp(vendos, "HELLO");
            LogApp(vendos, "MODR");
        }
        catch (Exception e)
        {
            Log.Error("StartHook after", e);
        }
    }
}
