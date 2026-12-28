using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using UI = H3Game.UnityEngine.UI;
using UnityEngine = H3Game.UnityEngine;
using Transform = H3Game.UnityEngine.Transform;
using Mathf = H3Game.UnityEngine.Mathf;
using Matrix4x4 = H3Game.UnityEngine.Matrix4x4;

namespace AppTest;

// Hook.Before and Hook.After: changes and skips methods of each kind on objects of its own, then stops.
static unsafe class EasyHooks
{
    static readonly List<string> heard = [];
    static readonly List<HookListener> listeners = [];
    static delegate* unmanaged<float, float, float, nint, float> inverseLerp;

    static string S(FormattableString s) => FormattableString.Invariant(s);
    static string S(Vector3 v) => S($"{v.x} {v.y} {v.z}");
    static bool Near(float a, float b) => MathF.Abs(a - b) < 0.001f;
    static bool Near(Vector3 a, Vector3 b) => (a - b).magnitude < 0.001f;

    static void StopAll()
    {
        foreach (HookListener l in listeners) l.Stop();
        listeners.Clear();
        heard.Clear();
    }

    static string Heard(string separator = ", ")
    {
        string all = string.Join(separator, heard);
        heard.Clear();
        return all;
    }

    [UnmanagedCallersOnly]
    static float InverseLerp(float a, float b, float t, nint m) => inverseLerp(a, b, t, m);

    static UnityEngine.GameObject Make(string name)
    {
        nint raw = UnityEngine.GameObject.GameClass.New();
        UnityEngine.GameObject.GameClass.Method(".ctor", "System.String").Invoke(raw, Il2Cpp.String(name));
        return new UnityEngine.GameObject(raw);
    }

    public static void Run(Action<string, bool> check)
    {
        UnityEngine.GameObject thing = Make("EasyHooks");
        try
        {
            Transform t = thing.transform!;
            Structs(t, check);
            Floats(check);
            Matrices(check);
            StructSelf(check);
            Objects(thing, t, check);
            Stack(check);
            Interfaces(thing, check);
            Refused(check);
            Speed(check);
        }
        finally
        {
            StopAll();
            UnityEngine.Object.Destroy(thing);
        }
        Frames(check);
    }

    static void Structs(Transform t, Action<string, bool> check)
    {
        // void with structs, from before and after, once with an ordinary function.
        listeners.Add(Hook.Before(Transform.Methods.SetPositionAndRotation, (Transform self, HookArg<Vector3> at, Quaternion r) =>
        {
            if (self != t) return;
            heard.Add(S($"before {S(at.Value)}, {r.y}"));
            at.Value += new Vector3(0, 10, 0);
        }));
        listeners.Add(Hook.Before(Transform.Methods.SetPositionAndRotation, (Transform self) =>
        {
            if (self == t) throw new InvalidOperationException("on purpose, in a hook");
        }));
        listeners.Add(Hook.After<Transform, Vector3>(Transform.Methods.SetPositionAndRotation, Placed));
        t.SetPositionAndRotation(new Vector3(1, 2, 3), new Quaternion(0, 1, 0, 0));
        string all = Heard("; ");
        check($"hooked void: {all}; it is at {S(t.position)}, turned {t.rotation.y}", all == "before 1 2 3, 1; after 1 12 3" && Near(t.position, new Vector3(1, 12, 3)) && Near(MathF.Abs(t.rotation.y), 1));

        StopAll();
        t.SetPositionAndRotation(new Vector3(1, 2, 3), new Quaternion(0, 0, 0, 1));
        check($"stopped: heard {heard.Count}, it is at {S(t.position)}", heard.Count == 0 && Near(t.position, new Vector3(1, 2, 3)));

        HookListener skip = Hook.Before(Transform.Methods.SetPositionAndRotation, (Transform self, HookCall call) =>
        {
            if (self == t) call.Skip();
        });
        listeners.Add(skip);
        listeners.Add(Hook.After(Transform.Methods.SetPositionAndRotation, (Transform self, HookCall call) => heard.Add($"skipped {call.Skipped}")));
        t.SetPositionAndRotation(new Vector3(7, 7, 7), new Quaternion(0, 0, 0, 1));
        skip.Stop();
        Vector3 skipped = t.position;
        t.SetPositionAndRotation(new Vector3(8, 8, 8), new Quaternion(0, 0, 0, 1));
        all = Heard();
        check($"skipping: {S(skipped)}, then {S(t.position)}; {all}", Near(skipped, new Vector3(1, 2, 3)) && Near(t.position, new Vector3(8, 8, 8)) && all == "skipped True, skipped False");
        StopAll();

        // Vector3 back.
        t.position = new Vector3(0, 0, 0);
        listeners.Add(Hook.After(Transform.Methods.TransformPoint, (Transform self, Vector3 p, HookCall<Vector3> call) =>
        {
            if (self == t) call.Result += p;
        }));
        Vector3 twice = t.TransformPoint(new Vector3(1, 2, 3));
        listeners.Add(Hook.Before(Transform.Methods.TransformPoint, (Transform self, HookCall<Vector3> call) =>
        {
            if (self == t) call.Skip(new Vector3(100, 200, 300));
        }));
        Vector3 instead = t.TransformPoint(new Vector3(1, 2, 3));
        check($"hooked Vector3: {S(twice)}, skipped {S(instead)}", Near(twice, new Vector3(2, 4, 6)) && Near(instead, new Vector3(101, 202, 303)));
        StopAll();

        // out parameters.
        listeners.Add(Hook.After(Transform.Methods.GetPositionAndRotation, (Transform self, HookArg<Vector3> at, Quaternion r) =>
        {
            heard.Add(S($"{S(at.Value)}, {r.w}"));
            at.Value = new Vector3(4, 5, 6);
        }));
        t.position = new Vector3(3, 2, 1);
        Vector3 position = default;
        Quaternion rotation = default;
        t.GetPositionAndRotation(ref position, ref rotation);
        all = Heard();
        check($"hooked out: {all}; given {S(position)}", all == "3 2 1, 1" && Near(position, new Vector3(4, 5, 6)));
        StopAll();
    }

    static void Placed(Transform self, Vector3 at) => heard.Add($"after {S(at)}");

    static void Floats(Action<string, bool> check)
    {
        float plain = Mathf.Lerp(0, 10, 0.5f);
        listeners.Add(Hook.Before(Mathf.Methods.Lerp, (float a, HookArg<float> b, float t) => b.Value *= 2));
        float doubled = Mathf.Lerp(0, 10, 0.5f);
        listeners.Add(Hook.After(Mathf.Methods.Lerp, (HookCall<float> call) => call.Result += 1));
        float more = Mathf.Lerp(0, 10, 0.5f);
        // From inside a hook on it.
        bool inside = false;
        listeners.Add(Hook.After(Mathf.Methods.Lerp, (float a, float b, float t) =>
        {
            if (inside) return;
            inside = true;
            heard.Add(S($"{a} {b} {t}, inside {Mathf.Lerp(100, 100, 0)}"));
            inside = false;
        }));
        float again = Mathf.Lerp(0, 10, 0.5f);
        string all = Heard();
        check(S($"hooked float: {plain}, {doubled}, {more}, {again}; {all}"), plain == 5 && doubled == 10 && more == 11 && again == 11 && all == "0 20 0.5, inside 101");

        listeners.RemoveAll(l =>
        {
            l.Stop();
            return true;
        });
        listeners.Add(Hook.Before(Mathf.Methods.Lerp, (float a, float b, float t, HookCall<float> call) => call.Skip(a + b + t)));
        // Two threads at once.
        int wrong = 0, done = 0;
        void Many(float start)
        {
            for (int i = 0; i < 2000; i++)
                if (Mathf.Lerp(start, i, 0.5f) != start + i + 0.5f) Interlocked.Increment(ref wrong);
            Interlocked.Increment(ref done);
        }
        var other = new Thread(() =>
        {
            nint attached = Il2Cpp.Api.thread_attach(Il2Cpp.Api.domain_get());
            try
            {
                Many(1000);
            }
            catch (Exception e)
            {
                Log.Error("hooks on another thread", e);
            }
            finally
            {
                Il2Cpp.Api.thread_detach(attached);
            }
        });
        other.Start();
        Many(0);
        bool ended = other.Join(5000);
        check($"hooked on two threads: {done} done, {wrong} wrong", ended && done == 2 && wrong == 0);
        StopAll();
        check("stopped float", Mathf.Lerp(0, 10, 0.5f) == 5);
    }

    // Ten floats, so the last three are on the stack, and the result goes in the caller's memory.
    static void Matrices(Action<string, bool> check)
    {
        listeners.Add(Hook.Before(Matrix4x4.Methods.TRS, (Vector3 at, Quaternion r, HookArg<Vector3> scale) =>
        {
            heard.Add(S($"{S(at)}, {r.w}, {S(scale.Value)}"));
            scale.Value *= 2;
        }));
        listeners.Add(Hook.After(Matrix4x4.Methods.TRS, (HookCall<Matrix4x4> call) =>
        {
            Matrix4x4 m = call.Result;
            m.m03 += 0.5f;
            call.Result = m;
        }));
        Matrix4x4 m = Matrix4x4.TRS(new Vector3(1, 2, 3), new Quaternion(0, 0, 0, 1), new Vector3(4, 5, 6));
        string all = Heard();
        check(S($"hooked matrix: {all}; {m.m00} {m.m11} {m.m22} {m.m33} {m.m03} {m.m13} {m.m23}"),
            all == "1 2 3, 1, 4 5 6" && m.m00 == 8 && m.m11 == 10 && m.m22 == 12 && m.m33 == 1 && m.m03 == 1.5f && m.m13 == 2 && m.m23 == 3);
        StopAll();
    }

    // A struct's method with a struct that is passed as a pointer; gives a bool.
    static void StructSelf(Action<string, bool> check)
    {
        var box = new UnityEngine.Bounds { m_Extents = new Vector3(1, 1, 1) };
        var far = new UnityEngine.Bounds { m_Center = new Vector3(5, 0, 0), m_Extents = new Vector3(1, 1, 1) };
        bool before = box.Intersects(far);
        listeners.Add(Hook.Before(UnityEngine.Bounds.Methods.Intersects, (UnityEngine.Bounds self, HookArg<UnityEngine.Bounds> other) =>
        {
            heard.Add($"{S(self.m_Extents)}, {S(other.Value.m_Center)}");
            other.Value = self;
        }));
        bool same = box.Intersects(far);
        listeners.Add(Hook.After(UnityEngine.Bounds.Methods.Intersects, (HookCall<bool> call) => call.Result = !call.Result));
        bool turned = box.Intersects(far);
        string all = Heard("; ");
        check($"hooked bool: {before}, {same}, {turned}; {all}; the caller's own {S(far.m_Center)}",
            !before && same && !turned && all == "1 1 1, 5 0 0; 1 1 1, 5 0 0" && far.m_Center.x == 5);
        StopAll();
    }

    // Strings, objects, and an exception in the game's method.
    static void Objects(UnityEngine.GameObject thing, Transform t, Action<string, bool> check)
    {
        listeners.Add(Hook.Before(UnityEngine.Object.GameClass.Method("set_name", "System.String"), (UnityEngine.Object self, HookArg<string?> name) =>
        {
            if (self == thing) name.Value += " renamed";
        }));
        thing.name = "EasyHooks";
        string? renamed = thing.name;
        listeners.Add(Hook.After(UnityEngine.Object.GameClass.Method("get_name"), (UnityEngine.Object self, HookCall<string?> call) =>
        {
            if (self == thing) call.Result = call.Result?.ToUpperInvariant();
        }));
        check($"hooked string: {renamed}, {thing.name}", renamed == "EasyHooks renamed" && thing.name == "EASYHOOKS RENAMED");
        StopAll();

        listeners.Add(Hook.After(Transform.Methods.GetChild, (Transform self, int index, HookCall<Transform?> call) =>
        {
            if (self != t) return;
            heard.Add($"child {index} {call.Result == null}");
            call.Result = self;
        }));
        Transform? none = null;
        try
        {
            none = t.GetChild(5);   // the game throws
            if (Pc.Is) none = t;
        }
        catch (Il2CppException) when (Pc.Is)
        {
            // There the caller gets it, as without a hook.
        }
        string all = Heard();
        listeners.Add(Hook.Before(Transform.Methods.GetChild, (Transform self, HookCall call) =>
        {
            if (self == t) call.Skip();
        }));
        Transform? itself = t.GetChild(5);
        check($"hooked, the game threw: {none == null}, heard '{all}'; skipped: {itself == t}, {Heard()}", none == null && all == "" && itself == t);
        StopAll();
    }

    // Twelve arguments. Always skipped: there are no textures.
    static void Stack(Action<string, bool> check)
    {
        const string T = "UnityEngine.Texture", I = "System.Int32";
        Il2CppMethod copy = UnityEngine.Graphics.GameClass.Method("CopyTexture", T, I, I, I, I, I, I, T, I, I, I, I);
        listeners.Add(Hook.Before(copy, (UnityEngine.Texture? a, int b, int c, int d, int e, int f, int g, UnityEngine.Texture? h, int i, int j, int k, int l, HookCall call) =>
        {
            heard.Add($"{a == null} {b} {c} {d} {e} {f} {g} {h == null} {i} {j} {k} {l}");
            call.Skip();
        }));
        UnityEngine.Graphics.CopyTexture(null, 1, 2, 3, 4, 5, 6, null, 7, -8, 9, 10);
        string all = Heard();
        check($"hooked twelve arguments: {all}", all == "True 1 2 3 4 5 6 True 7 -8 9 10");
        StopAll();
    }

    // The game asks a LayoutElement for its width as an ILayoutElement.
    static void Interfaces(UnityEngine.GameObject parent, Action<string, bool> check)
    {
        UnityEngine.GameObject box = Make("EasyHooks box");
        box.transform!.SetParent(parent.transform, false);
        var rect = box.AddComponent<UnityEngine.RectTransform>();
        var layout = box.AddComponent<UI.LayoutElement>();
        layout.preferredWidth = 50;
        float before = UI.LayoutUtility.GetPreferredWidth(rect);
        listeners.Add(Hook.After(UI.LayoutElement.GameClass.Method("get_preferredWidth"), (UI.LayoutElement self, HookCall<float> call) =>
        {
            if (self == layout) call.Result = 123;
        }));
        float after = UI.LayoutUtility.GetPreferredWidth(rect);
        check(S($"a call through an interface: {before}, hooked {after}"), before == 50 && after == 123);
        StopAll();
    }

    static void Refused(Action<string, bool> check)
    {
        void Throws<E>(string what, Action action) where E : Exception
        {
            try
            {
                action();
                check($"{what}: no exception", false);
            }
            catch (E e)
            {
                check($"{what}: {e.Message}", true);
            }
        }

        Il2CppMethod method = Transform.Methods.SetAsFirstSibling, place = Transform.Methods.SetPositionAndRotation;
        nint code = method.CodePointer, code2 = place.CodePointer;
        Throws<ArgumentException>("wrong object", () => Hook.After(method, (UnityEngine.Camera c) => { }));
        Throws<ArgumentException>("forgot the object", () => Hook.After(place, (Vector3 at) => { }));
        Throws<ArgumentException>("too many parameters", () => Hook.After(method, (Transform t, int more) => { }));
        Throws<ArgumentException>("wrong size", () => Hook.After(place, (Transform t, Quaternion at) => { }));
        Throws<ArgumentException>("nothing back", () => Hook.After(method, (Transform t, HookCall<bool> call) => { }));
        Throws<ArgumentException>("wrong result", () => Hook.After(Mathf.Methods.Lerp, (HookCall<int> call) => { }));
        Throws<NotSupportedException>("no code", () => Hook.After(Il2CppClass.Find("UnityEngine.UI", "ILayoutElement").Method("get_preferredWidth"), () => { }));
        check("and nothing was hooked", method.CodePointer == code && place.CodePointer == code2);
        Throws<MissingMemberException>("a changed event", () => GameEvent.Listen(UnityEngine.Canvas.GameClass, 0, "willRenderCanvases", (ref EventValues v) => { }, "UnityEngine.Something(System.Int32)"));

        void Install() => Hook.Install(Mathf.Methods.InverseLerp, (delegate* unmanaged<float, float, float, nint, float>)&InverseLerp,
            o => inverseLerp = (delegate* unmanaged<float, float, float, nint, float>)o);
        if (Pc.Is)
        {
            Throws<NotSupportedException>("a fast hook on PC", Install);
            return;
        }
        Install();
        Throws<InvalidOperationException>("the same hook twice", Install);
        check("it still works", Mathf.InverseLerp(0, 10, 5) == 0.5f);
    }

    static void Speed(Action<string, bool> check)
    {
        const int times = 5000;
        double Each()
        {
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < times; i++) Mathf.Repeat(i, 3);
            return Stopwatch.GetElapsedTime(start).TotalMicroseconds / times;
        }
        double plain = Each();
        int calls = 0;
        HookListener l = Hook.After(Mathf.Methods.Repeat, (float t, float length) => calls++);
        double hooked = Each();
        l.Stop();
        double stopped = Each();
        check(S($"microseconds for a call: {plain:F2}, hooked {hooked:F2}, stopped {stopped:F2}"), calls == times);
    }

    // A call that Unity makes itself.
    static void Frames(Action<string, bool> check)
    {
        int before = 0, after = 0;
        nint player = 0;
        HookListener a = Hook.Before(Player.Methods.Update, () => before++), b = Hook.After(Player.Methods.Update, (Player p) =>
        {
            after++;
            player = p;
        });
        GameLoop.After(0.5f, () =>
        {
            a.Stop();
            b.Stop();
            // This runs inside Player.Update, so the last one may not have come to its end.
            int seen = after;
            check($"Player.Update in half a second: {before} before, {after} after, on the player {player == (nint)Player.I}", before > 5 && before - after is 0 or 1 && player == (nint)Player.I);
            GameLoop.After(0.5f, () => check($"stopped: {after - seen} more", after - seen <= 1));
        });
    }
}
