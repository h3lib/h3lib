using System;
using System.Runtime.InteropServices;
using H3Lib;
using H3Lib.Unity;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// Hooks methods that take and return structs by value, one for each way arm64 passes them, then calls
// them through the game and compares what the hook saw and what came back.
static unsafe class StructHooks
{
    static delegate* unmanaged<nint, Vector3, nint, Vector3> point;
    static delegate* unmanaged<nint, Vector3, Quaternion, nint, void> place;
    static delegate* unmanaged<UnityEngine.Vector4, UnityEngine.Vector4, float, nint, UnityEngine.Vector4> lerp;
    static delegate* unmanaged<UnityEngine.Matrix4x4, nint, UnityEngine.Matrix4x4> inverse;
    static delegate* unmanaged<nint, UnityEngine.Bounds, nint, byte> intersects;
    static delegate* unmanaged<nint, UnityEngine.RectInt, nint, byte> overlaps;
    static delegate* unmanaged<Color, nint, Color32> toColor32;

    static bool watching;
    static string seen = "";

    static void Saw(FormattableString what)
    {
        if (watching) seen = FormattableString.Invariant(what);
    }

    static string S(Vector3 v) => FormattableString.Invariant($"{v.x} {v.y} {v.z}");
    static string S(Quaternion q) => FormattableString.Invariant($"{q.x} {q.y} {q.z} {q.w}");
    static string S(UnityEngine.Vector4 v) => FormattableString.Invariant($"{v.x} {v.y} {v.z} {v.w}");

    [UnmanagedCallersOnly]
    static Vector3 Point(nint self, Vector3 p, nint m) { Saw($"{S(p)}"); return point(self, p, m); }

    [UnmanagedCallersOnly]
    static void Place(nint self, Vector3 p, Quaternion r, nint m) { Saw($"{S(p)}, {S(r)}"); place(self, p, r, m); }

    [UnmanagedCallersOnly]
    static UnityEngine.Vector4 Lerp(UnityEngine.Vector4 a, UnityEngine.Vector4 b, float t, nint m) { Saw($"{S(a)}, {S(b)}, {t}"); return lerp(a, b, t, m); }

    [UnmanagedCallersOnly]
    static UnityEngine.Matrix4x4 Inverse(UnityEngine.Matrix4x4 a, nint m) { Saw($"{a.m00} {a.m11} {a.m22} {a.m33} {a.m03}"); return inverse(a, m); }

    [UnmanagedCallersOnly]
    static byte Intersects(nint self, UnityEngine.Bounds b, nint m) { Saw($"{S(b.m_Center)}, {S(b.m_Extents)}"); return intersects(self, b, m); }

    [UnmanagedCallersOnly]
    static byte Overlaps(nint self, UnityEngine.RectInt r, nint m) { Saw($"{r.m_XMin} {r.m_YMin} {r.m_Width} {r.m_Height}"); return overlaps(self, r, m); }

    [UnmanagedCallersOnly]
    static Color32 ToColor32(Color c, nint m) { Saw($"{c.r} {c.g} {c.b} {c.a}"); return toColor32(c, m); }

    public static void Run(Action<string, bool> check)
    {
        const string V3 = "UnityEngine.Vector3", V4 = "UnityEngine.Vector4", Q = "UnityEngine.Quaternion";
        Il2CppClass transform = UnityEngine.Transform.GameClass, color32 = Il2CppClass.Find("UnityEngine", "Color32");
        Il2CppMethod convert = color32.Method("op_Implicit", "UnityEngine.Color");
        if (Pc.Is)
        {
            Hook.Before(transform.Method("TransformPoint", V3), (UnityEngine.Transform self, Vector3 p) => Saw($"{S(p)}"));
            Hook.Before(transform.Method("SetPositionAndRotation", V3, Q), (UnityEngine.Transform self, Vector3 p, Quaternion r) => Saw($"{S(p)}, {S(r)}"));
            Hook.Before(UnityEngine.Vector4.GameClass.Method("Lerp", V4, V4, "System.Single"), (UnityEngine.Vector4 a, UnityEngine.Vector4 b, float f) => Saw($"{S(a)}, {S(b)}, {f}"));
            Hook.Before(UnityEngine.Matrix4x4.GameClass.Method("Inverse", "UnityEngine.Matrix4x4"), (UnityEngine.Matrix4x4 a) => Saw($"{a.m00} {a.m11} {a.m22} {a.m33} {a.m03}"));
            Hook.Before(UnityEngine.Bounds.GameClass.Method("Intersects", "UnityEngine.Bounds"), (UnityEngine.Bounds self, UnityEngine.Bounds b) => Saw($"{S(b.m_Center)}, {S(b.m_Extents)}"));
            Hook.Before(UnityEngine.RectInt.GameClass.Method("Overlaps", "UnityEngine.RectInt"), (UnityEngine.RectInt self, UnityEngine.RectInt r) => Saw($"{r.m_XMin} {r.m_YMin} {r.m_Width} {r.m_Height}"));
            Hook.Before(convert, (Color c) => Saw($"{c.r} {c.g} {c.b} {c.a}"));
        }
        else
        {
            Hook.Install(transform.Method("TransformPoint", V3), (delegate* unmanaged<nint, Vector3, nint, Vector3>)&Point, o => point = (delegate* unmanaged<nint, Vector3, nint, Vector3>)o);
            Hook.Install(transform.Method("SetPositionAndRotation", V3, Q), (delegate* unmanaged<nint, Vector3, Quaternion, nint, void>)&Place, o => place = (delegate* unmanaged<nint, Vector3, Quaternion, nint, void>)o);
            Hook.Install(UnityEngine.Vector4.GameClass.Method("Lerp", V4, V4, "System.Single"), (delegate* unmanaged<UnityEngine.Vector4, UnityEngine.Vector4, float, nint, UnityEngine.Vector4>)&Lerp, o => lerp = (delegate* unmanaged<UnityEngine.Vector4, UnityEngine.Vector4, float, nint, UnityEngine.Vector4>)o);
            Hook.Install(UnityEngine.Matrix4x4.GameClass.Method("Inverse", "UnityEngine.Matrix4x4"), (delegate* unmanaged<UnityEngine.Matrix4x4, nint, UnityEngine.Matrix4x4>)&Inverse, o => inverse = (delegate* unmanaged<UnityEngine.Matrix4x4, nint, UnityEngine.Matrix4x4>)o);
            Hook.Install(UnityEngine.Bounds.GameClass.Method("Intersects", "UnityEngine.Bounds"), (delegate* unmanaged<nint, UnityEngine.Bounds, nint, byte>)&Intersects, o => intersects = (delegate* unmanaged<nint, UnityEngine.Bounds, nint, byte>)o);
            Hook.Install(UnityEngine.RectInt.GameClass.Method("Overlaps", "UnityEngine.RectInt"), (delegate* unmanaged<nint, UnityEngine.RectInt, nint, byte>)&Overlaps, o => overlaps = (delegate* unmanaged<nint, UnityEngine.RectInt, nint, byte>)o);
            Hook.Install(convert, (delegate* unmanaged<Color, nint, Color32>)&ToColor32, o => toColor32 = (delegate* unmanaged<Color, nint, Color32>)o);
        }

        void Test(string name, string saw, string gives, Func<string> call)
        {
            seen = "not called";
            watching = true;
            string got = call();
            watching = false;
            check($"hook {name}: saw '{seen}', gave '{got}'", seen == saw && got == gives);
        }

        nint raw = UnityEngine.GameObject.GameClass.New();
        UnityEngine.GameObject.GameClass.Method(".ctor", "System.String").Invoke(raw, Il2Cpp.String("AppTestHooks"));
        UnityEngine.Transform t = new UnityEngine.GameObject(raw).transform!;
        Test("three floats and four", "1 2 3, 0 1 0 0", "1 2 3", () => { t.SetPositionAndRotation(new Vector3(1, 2, 3), new Quaternion(0, 1, 0, 0)); return S(t.position); });
        t.rotation = new Quaternion(0, 0, 0, 1);
        Test("three floats", "10 20 30", "11 22 33", () => S(t.TransformPoint(new Vector3(10, 20, 30))));
        Test("nine floats", "0 0 0 0, 2 4 6 8, 0.5", "1 2 3 4", () => S(UnityEngine.Vector4.Lerp(default, new UnityEngine.Vector4 { x = 2, y = 4, z = 6, w = 8 }, 0.5f)));
        Test("a matrix", "2 4 8 1 6", "0.5 0.25 0.125 1 -3", () =>
        {
            var i = UnityEngine.Matrix4x4.Inverse(new UnityEngine.Matrix4x4 { m00 = 2, m11 = 4, m22 = 8, m33 = 1, m03 = 6 });
            return FormattableString.Invariant($"{i.m00} {i.m11} {i.m22} {i.m33} {i.m03}");
        });
        var box = new UnityEngine.Bounds { m_Extents = new Vector3(1, 1, 1) };
        Test("bounds", "1 1 1, 0.5 0.5 0.5", "True", () => box.Intersects(new UnityEngine.Bounds { m_Center = new Vector3(1, 1, 1), m_Extents = new Vector3(0.5f, 0.5f, 0.5f) }).ToString());
        var rect = new UnityEngine.RectInt { m_Width = 10, m_Height = 10 };
        Test("four ints", "5 6 7 8", "True", () => rect.Overlaps(new UnityEngine.RectInt { m_XMin = 5, m_YMin = 6, m_Width = 7, m_Height = 8 }).ToString());
        Test("four floats to four bytes", "1 0 0.2 1", "255 0 51 255", () =>
        {
            var c = new Color(1, 0, 0.2f, 1);
            Color32 b = Il2Cpp.Unbox<Color32>(convert.Invoke(0, Arg.Of(&c)));
            return $"{b.r} {b.g} {b.b} {b.a}";
        });
        UnityEngine.Object.Destroy(t.gameObject);
    }
}
