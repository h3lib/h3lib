using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using H3Lib.Unity;
using UnityEngine = H3Game.UnityEngine;

namespace H3Lib;

// Makes sprites: from a PNG file, or launcher icons in white 5x7 block letters on transparent.
public static class VendoIcon
{
    const int Width = 512, Height = 128;

    // Five columns per character, lowest bit at the top.
    static readonly Dictionary<char, byte[]> Font = new()
    {
        ['A'] = [0x7E, 0x11, 0x11, 0x11, 0x7E], ['B'] = [0x7F, 0x49, 0x49, 0x49, 0x36], ['C'] = [0x3E, 0x41, 0x41, 0x41, 0x22],
        ['D'] = [0x7F, 0x41, 0x41, 0x22, 0x1C], ['E'] = [0x7F, 0x49, 0x49, 0x49, 0x41], ['F'] = [0x7F, 0x09, 0x09, 0x09, 0x01],
        ['G'] = [0x3E, 0x41, 0x49, 0x49, 0x7A], ['H'] = [0x7F, 0x08, 0x08, 0x08, 0x7F], ['I'] = [0x00, 0x41, 0x7F, 0x41, 0x00],
        ['J'] = [0x20, 0x40, 0x41, 0x3F, 0x01], ['K'] = [0x7F, 0x08, 0x14, 0x22, 0x41], ['L'] = [0x7F, 0x40, 0x40, 0x40, 0x40],
        ['M'] = [0x7F, 0x02, 0x0C, 0x02, 0x7F], ['N'] = [0x7F, 0x04, 0x08, 0x10, 0x7F], ['O'] = [0x3E, 0x41, 0x41, 0x41, 0x3E],
        ['P'] = [0x7F, 0x09, 0x09, 0x09, 0x06], ['Q'] = [0x3E, 0x41, 0x51, 0x21, 0x5E], ['R'] = [0x7F, 0x09, 0x19, 0x29, 0x46],
        ['S'] = [0x46, 0x49, 0x49, 0x49, 0x31], ['T'] = [0x01, 0x01, 0x7F, 0x01, 0x01], ['U'] = [0x3F, 0x40, 0x40, 0x40, 0x3F],
        ['V'] = [0x1F, 0x20, 0x40, 0x20, 0x1F], ['W'] = [0x3F, 0x40, 0x38, 0x40, 0x3F], ['X'] = [0x63, 0x14, 0x08, 0x14, 0x63],
        ['Y'] = [0x07, 0x08, 0x70, 0x08, 0x07], ['Z'] = [0x61, 0x51, 0x49, 0x45, 0x43], ['0'] = [0x3E, 0x51, 0x49, 0x45, 0x3E],
        ['1'] = [0x00, 0x42, 0x7F, 0x40, 0x00], ['2'] = [0x42, 0x61, 0x51, 0x49, 0x46], ['3'] = [0x21, 0x41, 0x45, 0x4B, 0x31],
        ['4'] = [0x18, 0x14, 0x12, 0x7F, 0x10], ['5'] = [0x27, 0x45, 0x45, 0x45, 0x39], ['6'] = [0x3C, 0x4A, 0x49, 0x49, 0x30],
        ['7'] = [0x01, 0x71, 0x09, 0x05, 0x03], ['8'] = [0x36, 0x49, 0x49, 0x49, 0x36], ['9'] = [0x06, 0x49, 0x49, 0x29, 0x1E],
        ['-'] = [0x08, 0x08, 0x08, 0x08, 0x08],
    };

    // From a PNG or JPG. Null if it can't be read (logged). Launcher icons look best at 512 x 128.
    public static UnityEngine.Sprite? FromFile(string path)
    {
        try
        {
            return FromBytes(File.ReadAllBytes(path));
        }
        catch (Exception e)
        {
            Log.Error($"loading picture {path}", e);
            return null;
        }
    }

    // icons/<name>.png from the mod's project folder, which the build puts into the mod. Null if there is
    // none. Made once, then shared.
    public static UnityEngine.Sprite? BuiltIn(string name) => BuiltIn(name, ModIdentity.Current.Assembly);

    internal static UnityEngine.Sprite? BuiltIn(string name, Assembly mod)
    {
        if (builtIn.TryGetValue((mod, name), out UnityEngine.Sprite? sprite)) return sprite;
        using Stream? file = mod.GetManifestResourceStream($"icons/{name}.png");
        if (file == null) return null;
        try
        {
            var bytes = new byte[file.Length];
            file.ReadExactly(bytes);
            return builtIn[(mod, name)] = FromBytes(bytes);
        }
        catch (Exception e)
        {
            Log.Error($"loading icon {name}", e);
            return null;
        }
    }

    static readonly Dictionary<(Assembly, string), UnityEngine.Sprite?> builtIn = new();

    static UnityEngine.Sprite? FromBytes(byte[] file)
    {
        GameArray<byte> data = GameArray.Of<byte>(Il2CppClass.Find("System", "Byte"), file);
        using var keep = new GcHandle(data);

        UnityEngine.Texture2D tex = VendoApps.NewTexture(4, 4);   // LoadImage resizes it
        if (!UnityEngine.ImageConversion.LoadImage(tex, data)) throw new InvalidDataException("not a PNG or JPG");
        return VendoApps.SpriteOf(tex);
    }

    // Characters it has no letter for are left blank.
    public static UnityEngine.Sprite? FromText(string text)
    {
        if (texts.TryGetValue(text, out UnityEngine.Sprite? made)) return made;
        var pixels = new Color32[Width * Height];
        int columns = Math.Max(1, text.Length * 6 - 1);
        int scale = Math.Clamp((Width - 32) / columns, 1, 14);
        int left = (Width - columns * scale) / 2, top = (Height + 7 * scale) / 2;   // rows count from the bottom
        for (int i = 0; i < text.Length; i++)
        {
            if (!Font.TryGetValue(char.ToUpperInvariant(text[i]), out byte[]? glyph)) continue;
            for (int col = 0; col < 5; col++)
                for (int row = 0; row < 7; row++)
                {
                    if ((glyph[col] >> row & 1) == 0) continue;
                    int x = left + (i * 6 + col) * scale, y = top - (row + 1) * scale;
                    if (x < 0 || x + scale > Width) continue;
                    for (int line = y; line < y + scale; line++)
                        pixels.AsSpan(line * Width + x, scale).Fill(new Color32(255, 255, 255));
                }
        }
        return texts[text] = VendoApps.MakeSprite(Width, Height, pixels);
    }

    static readonly Dictionary<string, UnityEngine.Sprite?> texts = new();   // made once each
}
