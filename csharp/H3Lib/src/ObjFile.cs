using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using H3Lib.Unity;

namespace H3Lib;

// Reads Wavefront .obj models and their .mtl materials. The files are right-handed with z towards the viewer
// and Unity is left-handed, so x is mirrored and triangles go the other way round, as in Unity's own import.
static class ObjFile
{
    // open: gets a file the model names, or null.
    public static List<ModelPart> Read(byte[] file, Func<string, byte[]?> open)
    {
        var points = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var parts = new List<ModelPart>();
        var byName = new Dictionary<string, ModelPart>();
        var materials = new Dictionary<string, ModelPart>();
        var made = new Dictionary<(ModelPart, int, int, int, int), int>();   // point, uv, normal, smoothing -> index in the part
        var rounded = new Dictionary<(int, int), Vector3>();                 // point, smoothing -> sum of normals
        var toRound = new List<(ModelPart, int, (int, int))>();
        var corners = new List<(int Point, int Uv, int Normal)>();
        ModelPart? part = null;
        string material = "";
        int smoothing = 0, faces = 0, number = 0;

        string text = Encoding.UTF8.GetString(file);
        if (text.Contains("\\\n") || text.Contains("\\\r\n")) text = text.Replace("\\\r\n", " ").Replace("\\\n", " ");
        foreach (ReadOnlySpan<char> whole in text.AsSpan().EnumerateLines())
        {
            number++;
            ReadOnlySpan<char> line = whole;
            int comment = line.IndexOf('#');
            if (comment >= 0) line = line[..comment];
            try
            {
                switch (Word(ref line))
                {
                    case "v": points.Add(new Vector3(-Number(ref line), Number(ref line), Number(ref line))); break;
                    case "vn": normals.Add(new Vector3(-Number(ref line), Number(ref line), Number(ref line))); break;
                    case "vt": uvs.Add(new Vector2(Number(ref line), line.IsWhiteSpace() ? 0 : Number(ref line))); break;
                    case "f": Face(line); break;
                    case "s":
                        smoothing = int.TryParse(line.Trim(), out int s) ? s : 0;
                        break;
                    case "usemtl":
                        material = line.Trim().ToString();
                        part = null;
                        break;
                    case "mtllib":
                        string names = line.Trim().ToString();
                        // One name with spaces, or several.
                        if (open(names) is { } all) ReadMaterials(all, open, materials);
                        else
                            foreach (string name in names.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                                if (open(name) is { } one) ReadMaterials(one, open, materials);
                                else Log.Warn($"no {name} for the model; its parts stay grey");
                        break;
                }
            }
            catch (Exception e) when (e is FormatException or ArgumentOutOfRangeException or InvalidDataException)
            {
                throw new InvalidDataException($"line {number}, '{whole.Trim()}': {e.Message}", e);
            }
        }
        foreach ((ModelPart p, int index, (int, int) at) in toRound)
        {
            Vector3 n = rounded[at];
            float length = n.magnitude;
            p.Normals[index] = length > 0 ? n / length : Vector3.up;
        }
        return parts;

        void Face(ReadOnlySpan<char> line)
        {
            corners.Clear();
            for (ReadOnlySpan<char> word = Word(ref line); word.Length > 0; word = Word(ref line))
                corners.Add((Index(ref word, points.Count), Index(ref word, uvs.Count), Index(ref word, normals.Count)));
            if (corners.Count < 3) return;   // a line or a dot
            foreach ((int point, _, _) in corners)
                if (point < 0) throw new InvalidDataException("a corner without a point");
            corners.Reverse();
            faces++;

            if (part == null && !byName.TryGetValue(material, out part))
            {
                part = new ModelPart(new Color(0.8f, 0.8f, 0.8f), material == "" ? "model" : material);
                if (materials.TryGetValue(material, out ModelPart? look)) CopyLook(look, part);
                byName[material] = part;
                parts.Add(part);
            }

            var flat = new Vector3[corners.Count];
            for (int i = 0; i < flat.Length; i++) flat[i] = points[corners[i].Point];
            Vector3 area = Area(flat);
            float length = area.magnitude;
            if (length == 0) return;   // no width, so nothing to see
            Vector3 facing = area / length;

            Span<int> index = corners.Count <= 64 ? stackalloc int[corners.Count] : new int[corners.Count];
            for (int i = 0; i < index.Length; i++)
            {
                (int point, int uv, int normal) = corners[i];
                // Without normals: sharp edges, unless the file says that these faces are one round surface.
                bool round = normal < 0 && smoothing != 0;
                var key = (part!, point, uv, normal, normal >= 0 ? 0 : round ? smoothing : -faces);
                if (round)
                {
                    rounded.TryGetValue((point, smoothing), out Vector3 sum);
                    rounded[(point, smoothing)] = sum + area;
                }
                if (made.TryGetValue(key, out index[i])) continue;
                made[key] = index[i] = part!.AddPoint(flat[i], normal >= 0 ? normals[normal] : facing, uv >= 0 ? uvs[uv] : default);
                if (round) toRound.Add((part, index[i], (point, smoothing)));
            }
            Split(flat, facing, index, part!.Triangles);
        }
    }

    // The way a polygon faces, as long as twice its area, whatever its shape.
    static Vector3 Area(Vector3[] p)
    {
        Vector3 sum = default;
        for (int i = 1; i < p.Length - 1; i++) sum += ModelPart.Cross(p[i] - p[0], p[i + 1] - p[0]);
        return sum;
    }

    // Cuts a polygon into triangles. It may have dents, so corners are cut off one at a time, each time one
    // that sticks out and has no other corner in it.
    static void Split(Vector3[] p, Vector3 facing, ReadOnlySpan<int> index, List<int> triangles)
    {
        var left = new List<int>(p.Length);
        for (int i = 0; i < p.Length; i++) left.Add(i);
        while (left.Count > 3)
        {
            int cut = -1;
            for (int i = 0; i < left.Count && cut < 0; i++)
            {
                int a = left[(i + left.Count - 1) % left.Count], b = left[i], c = left[(i + 1) % left.Count];
                if (Turn(p[a], p[b], p[c]) <= 0) continue;
                cut = i;
                foreach (int other in left)
                    if (other != a && other != b && other != c && p[other] != p[a] && p[other] != p[b] && p[other] != p[c]
                        && Turn(p[a], p[b], p[other]) >= 0 && Turn(p[b], p[c], p[other]) >= 0 && Turn(p[c], p[a], p[other]) >= 0)
                    {
                        cut = -1;
                        break;
                    }
            }
            if (cut < 0) cut = 0;   // crosses itself; any will do
            triangles.AddRange([index[left[(cut + left.Count - 1) % left.Count]], index[left[cut]], index[left[(cut + 1) % left.Count]]]);
            left.RemoveAt(cut);
        }
        triangles.AddRange([index[left[0]], index[left[1]], index[left[2]]]);

        // Above 0 when a, b, c turn the same way as the polygon.
        float Turn(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = ModelPart.Cross(b - a, c - a);
            return n.x * facing.x + n.y * facing.y + n.z * facing.z;
        }
    }

    // --- materials ---------------------------------------------------------------------------------

    static void ReadMaterials(byte[] file, Func<string, byte[]?> open, Dictionary<string, ModelPart> into)
    {
        ModelPart? m = null;
        bool colour = false, rough = false, metal = false, glass = false;
        foreach (ReadOnlySpan<char> whole in Encoding.UTF8.GetString(file).AsSpan().EnumerateLines())
        {
            ReadOnlySpan<char> line = whole;
            int comment = line.IndexOf('#');
            if (comment >= 0) line = line[..comment];
            try
            {
                string word = Word(ref line).ToString();
                if (word == "newmtl")
                {
                    m = into[line.Trim().ToString()] = new ModelPart(new Color(0.8f, 0.8f, 0.8f));
                    colour = rough = metal = false;
                    continue;
                }
                if (m == null) continue;
                switch (word)
                {
                    case "Kd":
                        m.Color = new Color(Number(ref line), Number(ref line), Number(ref line));
                        colour = true;
                        break;
                    case "Ke": m.Glow = new Color(Number(ref line), Number(ref line), Number(ref line)); break;
                    // How Blender turns roughness into this number, 0 to 1000.
                    case "Ns" when m.RoughFile == null && !rough: m.Roughness = 1 - MathF.Sqrt(Math.Clamp(Number(ref line) / 1000, 0, 1)); break;
                    case "Pr":
                        m.Roughness = Number(ref line);
                        rough = true;
                        break;
                    case "Pm":
                        m.Metal = Number(ref line);
                        metal = true;
                        break;
                    // A picture says it all, unless there is a number to multiply it by.
                    case "map_Pr":
                        m.RoughFile = Picture(line, open);
                        if (m.RoughFile != null && !rough) m.Roughness = 1;
                        break;
                    case "map_Pm":
                        m.MetalFile = Picture(line, open);
                        if (m.MetalFile != null && !metal) m.Metal = 1;
                        break;
                    case "norm" or "map_Bump" or "map_bump" or "bump": m.NormalFile = Picture(line, open); break;
                    case "d": glass |= Number(ref line) < 0.99f; break;
                    case "map_Kd":
                        m.TextureName = TextureName(line);
                        m.TextureFile = open(m.TextureName);
                        if (m.TextureFile == null) Log.Warn($"no {m.TextureName} for the model");
                        break;
                }
                // Some programs write black, or no colour at all, when there is a texture.
                if (m.TextureFile != null && (!colour || m.Color.r + m.Color.g + m.Color.b == 0)) m.Color = new Color(1, 1, 1);
            }
            catch (FormatException)
            {
                Log.Warn($"can't read '{whole.Trim()}' in the model's materials");
            }
        }
        if (glass) Log.Warn("see-through parts of the model are drawn solid");
    }

    static (string, byte[])? Picture(ReadOnlySpan<char> line, Func<string, byte[]?> open)
    {
        string name = TextureName(line);
        if (open(name) is { } file) return (name, file);
        Log.Warn($"no {name} for the model");
        return null;
    }

    // What is left after options such as -s 1 1 1.
    static string TextureName(ReadOnlySpan<char> line)
    {
        line = line.Trim();
        while (line.StartsWith("-"))
        {
            string option = Word(ref line).ToString();
            int values = option switch { "-s" or "-o" or "-t" => 3, "-mm" => 2, _ => 1 };
            for (int i = 0; i < values; i++)
            {
                ReadOnlySpan<char> rest = line;
                ReadOnlySpan<char> value = Word(ref rest);
                // -s, -o and -t can have fewer than three.
                if (values == 3 && !float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) break;
                line = rest;
            }
            line = line.Trim();
        }
        return line.ToString();
    }

    static void CopyLook(ModelPart from, ModelPart to)
    {
        to.Color = from.Color;
        to.Glow = from.Glow;
        to.Roughness = from.Roughness;
        to.Metal = from.Metal;
        to.TextureName = from.TextureName;
        to.TextureFile = from.TextureFile;
        to.NormalFile = from.NormalFile;
        to.RoughFile = from.RoughFile;
        to.MetalFile = from.MetalFile;
    }

    // --- words -------------------------------------------------------------------------------------

    // The next one, empty at the end of the line.
    static ReadOnlySpan<char> Word(ref ReadOnlySpan<char> line)
    {
        line = line.TrimStart();
        int end = line.IndexOfAny(' ', '\t');
        ReadOnlySpan<char> word = end < 0 ? line : line[..end];
        line = line[word.Length..];
        return word;
    }

    static float Number(ref ReadOnlySpan<char> line) => float.Parse(Word(ref line), NumberStyles.Float, CultureInfo.InvariantCulture);

    // One number of a corner such as 5/2/7, 5//7 or -1, as an index into what has been read so far; -1 if it
    // isn't given. In the file they count from 1, or back from the last with a minus.
    static int Index(ref ReadOnlySpan<char> corner, int count)
    {
        int slash = corner.IndexOf('/');
        ReadOnlySpan<char> number = slash < 0 ? corner : corner[..slash];
        corner = slash < 0 ? default : corner[(slash + 1)..];
        if (number.IsEmpty) return -1;
        int n = int.Parse(number, CultureInfo.InvariantCulture);
        int i = n > 0 ? n - 1 : count + n;
        if (n == 0 || i < 0 || i >= count) throw new InvalidDataException($"there is no number {n}, only {count}");
        return i;
    }
}
