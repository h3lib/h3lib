using System;
using System.Runtime.InteropServices;

namespace H3Lib.Unity;

// Unity's value types, laid out as the game has them so they pass straight to and from game calls.

[StructLayout(LayoutKind.Sequential)]
public struct Vector3(float x, float y, float z) : IEquatable<Vector3>
{
    public float x = x, y = y, z = z;

    public static Vector3 zero => new(0, 0, 0);
    public static Vector3 one => new(1, 1, 1);
    public static Vector3 up => new(0, 1, 0);
    public static Vector3 right => new(1, 0, 0);
    public static Vector3 forward => new(0, 0, 1);

    public readonly float magnitude => MathF.Sqrt(x * x + y * y + z * z);

    public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
    public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
    public static Vector3 operator -(Vector3 a) => new(-a.x, -a.y, -a.z);
    public static Vector3 operator *(Vector3 a, float d) => new(a.x * d, a.y * d, a.z * d);
    public static Vector3 operator *(float d, Vector3 a) => new(a.x * d, a.y * d, a.z * d);
    public static Vector3 operator /(Vector3 a, float d) => new(a.x / d, a.y / d, a.z / d);

    public readonly bool Equals(Vector3 o) => x == o.x && y == o.y && z == o.z;
    public override readonly bool Equals(object? obj) => obj is Vector3 v && Equals(v);
    public override readonly int GetHashCode() => HashCode.Combine(x, y, z);
    public static bool operator ==(Vector3 a, Vector3 b) => a.Equals(b);
    public static bool operator !=(Vector3 a, Vector3 b) => !a.Equals(b);

    // Same format as h3lib's C++ logs: "(1.00, 2.00, 3.00)".
    public override readonly string ToString() =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"({x:F2}, {y:F2}, {z:F2})");
}

[StructLayout(LayoutKind.Sequential)]
public struct Vector2(float x, float y)
{
    public float x = x, y = y;
    public override readonly string ToString() =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"({x:F2}, {y:F2})");
}

[StructLayout(LayoutKind.Sequential)]
public struct Quaternion(float x, float y, float z, float w)
{
    public float x = x, y = y, z = z, w = w;
    public static Quaternion identity => new(0, 0, 0, 1);
}

[StructLayout(LayoutKind.Sequential)]
public struct Color(float r, float g, float b, float a = 1f)
{
    public float r = r, g = g, b = b, a = a;
}

[StructLayout(LayoutKind.Sequential)]
public struct Color32(byte r, byte g, byte b, byte a = 255)
{
    public byte r = r, g = g, b = b, a = a;
}

[StructLayout(LayoutKind.Sequential)]
public struct Rect(float x, float y, float width, float height)
{
    public float x = x, y = y, width = width, height = height;
}
