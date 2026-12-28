using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using H3Lib.Unity;
using UnityEngine = H3Game.UnityEngine;

namespace H3Lib;

// Your own pictures on things in the game.
//
//   UnityEngine.Texture2D wood = GameTexture.Load(ModData.Combine("mymod/wood.png"));   // PNG or JPG
//   UnityEngine.Texture2D wood = GameTexture.BuiltIn("wood.png");                       // models/wood.png in the mod's folder
//   renderer.material = GameMaterial.New(new Color(1, 1, 1), wood);
//
// They stay until GameTexture.Free, so load each once. One of 1024 x 1024 takes about 5 MB.
// The game's materials don't use a picture's alpha to see through it but for how rough it is: 255 is
// matt, 0 is shiny. solid: true makes all of it matt.
//
// For the maps of a material, see GameMaterial.SetMaps:
//
//   GameTexture.Load(path, TextureKind.Normal);       // a normal map as Blender and glTF have them, with y up
//   GameTexture.Load(path, TextureKind.RoughMetal);   // red: shade, green: roughness, blue: metal, as in glTF
//
// Besides PNG and JPG it reads .ktx (version 1) with ASTC in it, which the game's own pictures are: a sixth of the
// memory or less. The bottom row comes first in it, and a normal map must have x in alpha and y in the rest already.
//
// On Unity's thread only.
public enum TextureKind { Color, Normal, RoughMetal }

public static class GameTexture
{
    public static UnityEngine.Texture2D Load(string path, TextureKind kind) => FromBytes(File.ReadAllBytes(path), kind, path);

    public static UnityEngine.Texture2D BuiltIn(string name, TextureKind kind)
    {
        System.Reflection.Assembly mod = ModIdentity.Current.Assembly;
        return FromBytes(ModelFiles.BuiltIn("models/" + name, mod) ?? throw ModelFiles.NotBuiltIn(name, mod), kind, name);
    }

    public static UnityEngine.Texture2D FromBytes(byte[] file, TextureKind kind, string name = "texture")
    {
        if (kind == TextureKind.Color || IsKtx(file)) return FromBytes(file, false, name, kind != TextureKind.Color);
        (int width, int height, Color32[] pixels) = Pixels(file, name);
        if (kind == TextureKind.Normal)
        {
            long blue = 0;
            foreach (Color32 p in pixels) blue += p.b;
            if (blue / pixels.Length < 150) throw new InvalidDataException($"{name} is not a normal map: those are mostly blue");
            // The game's shader wants x in alpha and y in the rest.
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32 { r = pixels[i].g, g = pixels[i].g, b = pixels[i].g, a = pixels[i].r };
        }
        return Numbers(width, height, pixels, name);
    }

    public static UnityEngine.Texture2D Load(string path, bool solid = false) => FromBytes(File.ReadAllBytes(path), solid, path);

    public static UnityEngine.Texture2D BuiltIn(string name, bool solid = false)
    {
        Assembly mod = ModIdentity.Current.Assembly;
        return FromBytes(ModelFiles.BuiltIn("models/" + name, mod) ?? throw ModelFiles.NotBuiltIn(name, mod), solid, name);
    }

    // The contents of a PNG or JPG file.
    public static UnityEngine.Texture2D FromBytes(byte[] file, bool solid = false, string name = "texture") => FromBytes(file, solid, name, false);

    static UnityEngine.Texture2D FromBytes(byte[] file, bool solid, string name, bool linear)
    {
        if (IsKtx(file)) return FromKtx(file, name, linear);
        UnityEngine.Texture2D texture = New(4, 4, name);   // LoadImage resizes it
        try
        {
            using (var data = new GcHandle(UnityAsset.Array("System", "Byte", file)))
                if (!UnityEngine.ImageConversion.LoadImage(texture, GameArray<byte>.From(data.Target, GameItem.Value<byte>())))
                    throw new InvalidDataException($"{name} is not a PNG or JPG");
            if (solid && HasAlpha(file)) MakeSolid(texture);
            texture.Apply(true, true);   // makes the smaller versions, and gives up the copy in normal memory
            return texture;
        }
        catch
        {
            Free(texture);
            throw;
        }
    }

    // From your own pixels, row by row from the bottom.
    public static UnityEngine.Texture2D FromPixels(int width, int height, ReadOnlySpan<Color32> pixels, string name = "texture")
    {
        if (width <= 0 || height <= 0 || pixels.Length != (long)width * height)
            throw new ArgumentException($"{pixels.Length} pixels for a {width}x{height} texture");
        UnityEngine.Texture2D texture = New(width, height, name);
        using (var data = new GcHandle(UnityAsset.Array("UnityEngine", "Color32", pixels)))
            texture.SetPixels32(GameArray<Color32>.From(data.Target, GameItem.Value<Color32>()));
        texture.Apply(true, true);
        return texture;
    }

    // Not colours, so the graphics chip must not brighten them.
    internal static UnityEngine.Texture2D Numbers(int width, int height, ReadOnlySpan<Color32> pixels, string name)
    {
        UnityEngine.Texture2D texture = New(width, height, name, UnityEngine.TextureFormat.RGBA32, true, true);
        using (var data = new GcHandle(UnityAsset.Array("UnityEngine", "Color32", pixels)))
            texture.SetPixels32(GameArray<Color32>.From(data.Target, GameItem.Value<Color32>()));
        texture.Apply(true, true);
        return texture;
    }

    // What is in a PNG or JPG, the bottom row first.
    internal static unsafe (int Width, int Height, Color32[] Pixels) Pixels(byte[] file, string name)
    {
        UnityEngine.Texture2D texture = New(4, 4, name);
        try
        {
            using (var data = new GcHandle(UnityAsset.Array("System", "Byte", file)))
                if (!UnityEngine.ImageConversion.LoadImage(texture, GameArray<byte>.From(data.Target, GameItem.Value<byte>())))
                    throw new InvalidDataException($"{name} is not a PNG or JPG");
            using var pixels = new GcHandle(texture.GetPixels32());
            return (texture.width, texture.height, new ReadOnlySpan<Color32>(Il2Cpp.ArrayData<Color32>(pixels.Target), (int)Il2Cpp.ArrayLength(pixels.Target)).ToArray());
        }
        finally
        {
            Free(texture);
        }
    }

    static readonly byte[] KtxStart = [0xAB, (byte)'K', (byte)'T', (byte)'X', (byte)' ', (byte)'1', (byte)'1', 0xBB, 0x0D, 0x0A, 0x1A, 0x0A];

    internal static bool IsKtx(byte[] file) => file.AsSpan().StartsWith(KtxStart);

    // Twelve bytes to know it by, thirteen numbers, notes of any length, and then each size with its length before it.
    static UnityEngine.Texture2D FromKtx(byte[] file, string name, bool linear)
    {
        uint Number(int at) => at + 4 <= file.Length ? BitConverter.ToUInt32(file, at) : throw new InvalidDataException($"{name} is cut off");
        if (Number(12) != 0x04030201) throw new InvalidDataException($"{name}: big-endian .ktx files aren't read");
        // OpenGL's numbers for ASTC; those for sRGB are 32 higher.
        (UnityEngine.TextureFormat format, int block) = (Number(28) >= 0x93D0 ? Number(28) - 0x20 : Number(28)) switch
        {
            0x93B0 => (UnityEngine.TextureFormat.ASTC_4x4, 4),
            0x93B2 => (UnityEngine.TextureFormat.ASTC_5x5, 5),
            0x93B4 => (UnityEngine.TextureFormat.ASTC_6x6, 6),
            0x93B7 => (UnityEngine.TextureFormat.ASTC_8x8, 8),
            _ => throw new InvalidDataException($"{name}: only ASTC of 4x4, 5x5, 6x6 or 8x8 is read from a .ktx"),
        };
        int width = (int)Number(36), height = (int)Number(40), mips = Math.Max(1, (int)Number(56));
        int whole = 1 + System.Numerics.BitOperations.Log2((uint)Math.Max(width, height));
        if (width is < 1 or > 8192 || height is < 1 or > 8192 || Number(44) > 1 || Number(48) > 1 || Number(52) != 1) throw new InvalidDataException($"{name} isn't one flat picture");
        if (mips != 1 && mips != whole) throw new InvalidDataException($"{name} has {mips} sizes, not 1 or all {whole}");
        var data = new List<byte>();
        long at = 64L + Number(60);
        for (int i = 0; i < mips; i++)
        {
            if (at + 4 > file.Length) throw new InvalidDataException($"{name} is cut off");
            int size = (int)Number((int)at), w = Math.Max(1, width >> i), h = Math.Max(1, height >> i);
            if (size != (w + block - 1) / block * ((h + block - 1) / block) * 16 || at + 4 + size > file.Length) throw new InvalidDataException($"{name}: size {i + 1} has {size} bytes");
            data.AddRange(file.AsSpan((int)at + 4, size));
            at += 4 + size;   // always whole blocks of 16, so nothing between them
        }
        if (MonoLayer.Active && !UnityEngine.SystemInfo.SupportsTextureFormat(format)) throw new InvalidDataException($"{name}: this graphics card can't show {format}, which is for Quest; use a PNG for PC");
        UnityEngine.Texture2D texture = New(width, height, name, format, mips > 1, linear);
        try
        {
            using (var array = new GcHandle(UnityAsset.Array<byte>("System", "Byte", data.ToArray())))
                texture.LoadRawTextureData(GameArray<byte>.From(array.Target, GameItem.Value<byte>()));
            texture.Apply(false, true);
            return texture;
        }
        catch
        {
            Free(texture);
            throw;
        }
    }

    // Whatever still uses it turns white.
    public static void Free(UnityEngine.Texture2D texture) => UnityAsset.Destroy(texture);

    static unsafe UnityEngine.Texture2D New(int width, int height, string name, UnityEngine.TextureFormat kind = UnityEngine.TextureFormat.RGBA32, bool mipmaps = true, bool linear = false)
    {
        Il2CppClass c = UnityEngine.Texture2D.GameClass;
        var texture = new UnityEngine.Texture2D(c.New());
        using var keep = new GcHandle(texture);
        int format = (int)kind;
        c.Method(".ctor", "System.Int32", "System.Int32", "UnityEngine.TextureFormat", "System.Boolean", "System.Boolean")
            .Invoke(texture, Arg.Of(&width), Arg.Of(&height), Arg.Of(&format), Arg.Of(&mipmaps), Arg.Of(&linear));
        UnityAsset.Keep(texture, name);
        return texture;
    }

    // A PNG says in its header whether it has alpha; a JPG never does.
    static bool HasAlpha(byte[] file) => file.Length > 25 && file[0] == 0x89 && file[25] != 2 && file[25] != 0;

    static unsafe void MakeSolid(UnityEngine.Texture2D texture)
    {
        using var pixels = new GcHandle(texture.GetPixels32());
        var all = new Span<Color32>(Il2Cpp.ArrayData<Color32>(pixels.Target), (int)Il2Cpp.ArrayLength(pixels.Target));
        foreach (ref Color32 p in all) p.a = 255;
        texture.SetPixels32(GameArray<Color32>.From(pixels.Target, GameItem.Value<Color32>()));
    }
}

// Meshes, materials and textures we made. Unity throws away the ones that no object in a scene uses when
// it changes scenes, and only ever frees the others when told to.
static unsafe class UnityAsset
{
    static readonly Dictionary<nint, GcHandle> kept = new();

    public static void Keep(UnityEngine.Object asset, string name)
    {
        kept[asset.Ptr] = new GcHandle(asset);
        asset.name = name;
        asset.hideFlags = UnityEngine.HideFlags.DontUnloadUnusedAsset;
    }

    public static void Destroy(UnityEngine.Object? asset)
    {
        if (asset is null || !kept.Remove(asset.Ptr, out GcHandle? handle)) return;
        if (UnityEngine.Object.IsNativeObjectAlive(asset)) UnityEngine.Object.Destroy(asset);
        handle.Dispose();
    }

    public static bool IsAlive(UnityEngine.Object? asset) =>
        asset is not null && kept.ContainsKey(asset.Ptr) && UnityEngine.Object.IsNativeObjectAlive(asset);

    // A game array of plain values, copied in one go: a mesh can have a hundred thousand.
    public static nint Array<T>(string ns, string name, ReadOnlySpan<T> values) where T : unmanaged
    {
        nint array = Il2Cpp.Api.array_new(Il2CppClass.Find(ns, name).Ptr, (nuint)values.Length);
        values.CopyTo(new Span<T>(Il2Cpp.ArrayData<T>(array), values.Length));
        return array;
    }
}

// Files next to a model, on disk or put into the mod by the build.
static class ModelFiles
{
    // By its path in the mod's folder; capitals don't matter. Null if there is none.
    public static byte[]? BuiltIn(string path, Assembly mod)
    {
        string? name = mod.GetManifestResourceNames().FirstOrDefault(n => string.Equals(n, path, StringComparison.OrdinalIgnoreCase));
        if (name == null) return null;
        using Stream file = mod.GetManifestResourceStream(name)!;
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    public static FileNotFoundException NotBuiltIn(string name, Assembly mod)
    {
        string[] there = mod.GetManifestResourceNames().Where(n => n.StartsWith("models/")).Select(n => n[7..]).ToArray();
        return new FileNotFoundException($"no {name} in the mod; {(there.Length == 0 ? "its models folder is empty" : "there is " + string.Join(", ", there))}");
    }

    // A file that a model names. Models are often moved to another PC without their folders, so if it isn't
    // where they say, it may be right beside them. Android minds capitals and Windows doesn't.
    public static byte[]? Beside(string model, string name)
    {
        name = name.Replace('\\', '/');
        string folder = model.Contains('/') ? model[..model.LastIndexOf('/')] : "";
        foreach (string path in (string[])[Path.Combine(folder, name), Path.Combine(folder, name[(name.LastIndexOf('/') + 1)..])])
        {
            if (File.Exists(path)) return File.ReadAllBytes(path);
            string dir = Path.GetDirectoryName(path) ?? "";
            string? other = !Directory.Exists(dir) ? null
                : Directory.EnumerateFiles(dir).FirstOrDefault(f => string.Equals(Path.GetFileName(f), Path.GetFileName(path), StringComparison.OrdinalIgnoreCase));
            if (other != null) return File.ReadAllBytes(other);
        }
        return null;
    }

    public static byte[]? BuiltInBeside(string model, string name, Assembly mod)
    {
        name = name.Replace('\\', '/');
        string folder = model[..(model.LastIndexOf('/') + 1)];
        return BuiltIn(folder + name, mod) ?? BuiltIn(folder + name[(name.LastIndexOf('/') + 1)..], mod);
    }
}
