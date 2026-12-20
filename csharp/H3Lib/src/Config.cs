using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace H3Lib;

// Mod files on the device. Every mod's own files go under ModData.Path; Venture maps /sdcard to
// %LOCALAPPDATA%\Venture\data\users\<user>\<game>\external on PC.
public static class ModData
{
    public const string Path = "/sdcard/ModData/com.rustltd.h3vr2";

    public static string Combine(string relative) => Path + "/" + relative;
}

// A key=value config file: one pair per line, '#' or ';' starts a comment line, spaces around key
// and value are trimmed. A missing file is just an empty config. Same format as h3lib's C++ Config.
//
//   var cfg = Config.Load(ModData.Combine("mymod.cfg"));
//   int step = cfg.GetInt("step", 4);
public sealed class Config
{
    readonly Dictionary<string, string> _values = new();

    public IReadOnlyDictionary<string, string> Values => _values;

    public static Config Load(string path)
    {
        try
        {
            return Parse(File.Exists(path) ? File.ReadAllText(path) : "");
        }
        catch (IOException)
        {
            return new Config();
        }
    }

    public static Config Parse(string text)
    {
        var c = new Config();
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
            int eq = line.IndexOf('=');
            if (eq < 0) continue;
            c._values[line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }
        return c;
    }

    public bool Has(string key) => _values.ContainsKey(key);

    public string Get(string key, string def = "") => _values.TryGetValue(key, out string? v) ? v : def;

    // Leading integer of the value like C's atoi ("12abc" -> 12, "abc" -> 0), else def.
    public int GetInt(string key, int def)
    {
        if (!_values.TryGetValue(key, out string? v)) return def;
        int i = 0, sign = 1, n = 0;
        if (i < v.Length && (v[i] == '-' || v[i] == '+')) sign = v[i++] == '-' ? -1 : 1;
        while (i < v.Length && char.IsAsciiDigit(v[i])) n = n * 10 + (v[i++] - '0');
        return sign * n;
    }

    public float GetFloat(string key, float def) =>
        _values.TryGetValue(key, out string? v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f)
            ? f
            : _values.ContainsKey(key) ? 0f : def;

    // 1/true/yes/on and 0/false/no/off; anything else gives def.
    public bool GetBool(string key, bool def)
    {
        if (!_values.TryGetValue(key, out string? v)) return def;
        return v switch
        {
            "1" or "true" or "yes" or "on" => true,
            "0" or "false" or "no" or "off" => false,
            _ => def,
        };
    }
}
