using System;
using System.Collections.Generic;
using System.IO;
using H3Lib.Unity;
using UnityEngine = H3Game.UnityEngine;

namespace H3Lib;

// The triangles of a GameModel that have one material. Build them from shapes:
//
//   ModelPart wood = model.AddPart(new Color(0.6f, 0.4f, 0.2f));
//   wood.AddBox(new Vector3(0, 0.05f, 0), new Vector3(0.3f, 0.1f, 0.2f));   // middle and size, in metres
//
// or one by one with AddTriangle and AddQuad, or by filling Points and Triangles yourself. x is right, y up
// and z forward. Works on any thread. After changing a model that is in the scene, call its Refresh.
public sealed class ModelPart
{
    public string Name;
    public Color Color;
    public UnityEngine.Texture2D? Texture;    // from GameTexture; multiplied by the colour
    // Its bumps, and red: shade, green: roughness, blue: metal; from GameTexture with a TextureKind. The picture's roughness and
    // metal are multiplied by the two below.
    public UnityEngine.Texture2D? NormalMap, RoughMetalMap;
    public float Roughness = 0.8f;            // 0 is like a mirror, 1 is matt
    public float Metal;                       // 0 or 1
    public Color Glow;                        // the colour it gives off by itself
    public bool BothSides;                    // drawn from behind too

    // Triangles has three numbers for each: which Points, clockwise when you look at the front. Normals and
    // Uvs, where they are given, have one for each point.
    public readonly List<Vector3> Points = new();
    public readonly List<Vector3> Normals = new();
    public readonly List<Vector2> Uvs = new();
    public readonly List<int> Triangles = new();

    // The picture a model file asks for, until it is made into a texture.
    internal string? TextureName;
    internal byte[]? TextureFile;
    internal (string Name, byte[] File)? NormalFile, RoughFile, MetalFile;

    internal bool HasNormalMap => NormalMap is not null || NormalFile != null;

    public ModelPart(Color color, string name = "part")
    {
        Color = color;
        Name = name;
    }

    public int AddPoint(Vector3 at, Vector3 normal, Vector2 uv)
    {
        Points.Add(at);
        Normals.Add(normal);
        Uvs.Add(uv);
        return Points.Count - 1;
    }

    // Clockwise when you look at the front.
    public void AddTriangle(Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 n = Normal(a, b, c);
        int first = AddPoint(a, n, new Vector2(0, 0));
        AddPoint(b, n, new Vector2(0, 1));
        AddPoint(c, n, new Vector2(1, 0));
        Triangles.AddRange([first, first + 1, first + 2]);
    }

    // Seen from the front: bottom left, top left, top right, bottom right. A texture fills it.
    public void AddQuad(Vector3 bottomLeft, Vector3 topLeft, Vector3 topRight, Vector3 bottomRight)
    {
        Vector3 n = Normal(bottomLeft, topLeft, topRight);
        int first = AddPoint(bottomLeft, n, new Vector2(0, 0));
        AddPoint(topLeft, n, new Vector2(0, 1));
        AddPoint(topRight, n, new Vector2(1, 1));
        AddPoint(bottomRight, n, new Vector2(1, 0));
        Triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
    }

    // A texture is on each side.
    public void AddBox(Vector3 center, Vector3 size)
    {
        Vector3 x = new(size.x / 2, 0, 0), y = new(0, size.y / 2, 0), z = new(0, 0, size.z / 2);
        Side(z, y);
        Side(-z, y);
        Side(x, y);
        Side(-x, y);
        Side(y, z);
        Side(-y, z);

        void Side(Vector3 outward, Vector3 up)
        {
            // To the right for someone who looks at that side.
            Vector3 right = outward.y != 0 ? (outward.y > 0 ? x : -x) : outward.z != 0 ? (outward.z > 0 ? -x : x) : outward.x > 0 ? z : -z;
            Vector3 c = center + outward;
            AddQuad(c - right - up, c - right + up, c + right + up, c + right - up);
        }
    }

    // A texture goes once around it.
    public void AddBall(Vector3 center, float diameter)
    {
        const int Around = 24, Down = 12;
        int first = Points.Count;
        for (int j = 0; j <= Down; j++)
            for (int i = 0; i <= Around; i++)
            {
                (float sin, float cos) = MathF.SinCos(MathF.PI * j / Down);
                (float x, float z) = MathF.SinCos(2 * MathF.PI * i / Around);
                var n = new Vector3(-x * sin, cos, -z * sin);
                AddPoint(center + n * (diameter / 2), n, new Vector2(1 - (float)i / Around, 1 - (float)j / Down));
            }
        for (int j = 0; j < Down; j++)
            for (int i = 0; i < Around; i++)
            {
                int a = first + j * (Around + 1) + i, below = a + Around + 1;
                if (j > 0) Triangles.AddRange([a, below, a + 1]);
                if (j < Down - 1) Triangles.AddRange([a + 1, below, below + 1]);
            }
    }

    // Standing up. A texture goes once around it, and is on both ends.
    public void AddCylinder(Vector3 center, float diameter, float height)
    {
        const int Around = 24;
        float r = diameter / 2;
        var up = new Vector3(0, height / 2, 0);
        int side = Points.Count;
        for (int i = 0; i <= Around; i++)
        {
            (float x, float z) = MathF.SinCos(2 * MathF.PI * i / Around);
            var n = new Vector3(-x, 0, -z);
            AddPoint(center + n * r - up, n, new Vector2(1 - (float)i / Around, 0));
            AddPoint(center + n * r + up, n, new Vector2(1 - (float)i / Around, 1));
        }
        for (int i = 0; i < Around; i++)
        {
            int a = side + i * 2;
            Triangles.AddRange([a, a + 3, a + 1, a, a + 2, a + 3]);
        }
        foreach (float end in (float[])[1, -1])
        {
            var n = new Vector3(0, end, 0);
            int middle = AddPoint(center + up * end, n, new Vector2(0.5f, 0.5f));
            for (int i = 0; i <= Around; i++)
            {
                (float x, float z) = MathF.SinCos(2 * MathF.PI * i / Around);
                AddPoint(center + up * end + new Vector3(x * r, 0, z * r), n, new Vector2(0.5f + x / 2, 0.5f + z * end / 2));
            }
            for (int i = 1; i <= Around; i++)
                Triangles.AddRange(end > 0 ? [middle, middle + i, middle + i + 1] : [middle, middle + i + 1, middle + i]);
        }
    }

    // The way the front of a triangle faces, 1 long. Zero for one without area.
    internal static Vector3 Normal(Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 n = Cross(b - a, c - a);
        float length = n.magnitude;
        return length > 0 ? n / length : default;
    }

    internal static Vector3 Cross(Vector3 a, Vector3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);

    // Makes lists that were left out, and stops mistakes that Unity would only complain about in its own log.
    internal void Complete()
    {
        string What() => $"part {Name}";
        if (Triangles.Count % 3 != 0) throw new InvalidDataException($"{What()}: Triangles has {Triangles.Count} numbers, not three for each");
        foreach (int i in Triangles)
            if ((uint)i >= (uint)Points.Count) throw new InvalidDataException($"{What()}: a triangle uses point {i}, but there are {Points.Count}");
        if (Normals.Count > Points.Count || Uvs.Count > Points.Count) throw new InvalidDataException($"{What()}: more normals or uvs than points");
        while (Uvs.Count < Points.Count) Uvs.Add(default);
        int given = Normals.Count;
        if (given == Points.Count) return;
        while (Normals.Count < Points.Count) Normals.Add(default);
        // Rounded: what the triangles around a point face on average, large ones more.
        for (int t = 0; t < Triangles.Count; t += 3)
        {
            Vector3 n = Cross(Points[Triangles[t + 1]] - Points[Triangles[t]], Points[Triangles[t + 2]] - Points[Triangles[t]]);
            for (int k = 0; k < 3; k++)
                if (Triangles[t + k] >= given) Normals[Triangles[t + k]] += n;
        }
        for (int i = given; i < Normals.Count; i++)
        {
            float length = Normals[i].magnitude;
            Normals[i] = length > 0 ? Normals[i] / length : Vector3.up;
        }
    }
}
