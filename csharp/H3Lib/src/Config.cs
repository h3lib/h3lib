using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;

namespace H3Lib;

// Mod files on the device. Every mod's own files go under ModData.Path; Venture maps /sdcard to
// %LOCALAPPDATA%\Venture\data\users\<user>\<game>\external on PC.
public static class ModData
{
    public const string Path = "/sdcard/ModData/com.rustltd.h3vr2";

    // Where that is in this game: the same, or a folder of the PC version. Combine uses it, so use that rather than Path.
    public static string Folder { get; internal set; } = Path;

    public static string Combine(string relative) => Folder + "/" + relative;
}

// A key=value config file: one pair per line, '#' or ';' starts a comment line, spaces around key
// and value are trimmed. A missing file is just an empty config. Same format as h3lib's C++ Config.
//
//   var cfg = Config.Load(ModData.Combine("mymod.cfg"));
//   int step = cfg.GetInt("step", 4);
//
// To change settings while playing, use Config.Shared: one Config per file for the whole mod, which
// writes itself back shortly after a Set and keeps the file's comments.
//
//   var settings = Config.Shared(ModData.Combine("mymod.cfg"));
//   settings.Set("step", 5);
//
// Shared also notices when the file is changed by something else (checked once a second at most), so
// call it each time instead of keeping what it returns.
//
// Use it from the game's main thread.
public sealed class Config
{
    readonly Dictionary<string, string> _values = new();
    readonly List<string> _lines = new();   // the file as it was, for saving
    string? _path;                          // only for Shared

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
        foreach (string raw in text.TrimEnd().Split('\n'))
        {
            c._lines.Add(raw.TrimEnd());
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

    // --- changing and saving -----------------------------------------------------------------------

    static readonly Dictionary<string, Config> shared = new();
    readonly List<(string Key, Func<bool> Changed)> _watchers = new();
    Timer? _saver;
    bool _unsaved;
    DateTime _written;   // the file's time when we last read or wrote it
    long _checked;

    public static Config Shared(string path)
    {
        if (shared.TryGetValue(path, out Config? c))
        {
            if (Environment.TickCount64 - c._checked >= 1000) c.Reload();
            return c;
        }
        DateTime written = File.GetLastWriteTimeUtc(path);
        c = Load(path);
        c._path = path;
        c._written = written;
        c._checked = Environment.TickCount64;
        return shared[path] = c;
    }

    public void Set(string key, bool value) => Set(key, value ? "on" : "off");
    public void Set(string key, int value) => Set(key, value.ToString(CultureInfo.InvariantCulture));
    public void Set(string key, float value) => Set(key, value.ToString(CultureInfo.InvariantCulture));

    public void Set(string key, string value)
    {
        if (key.Trim() != key || key.Length == 0 || key[0] is '#' or ';' || key.Contains('=') || (key + value).AsSpan().ContainsAny('\n', '\r'))
            throw new ArgumentException($"can't be saved in a config file: '{key}' = '{value}'");
        value = value.Trim();
        if (_path != null) Reload();   // don't write old values over someone else's
        if (_values.TryGetValue(key, out string? old) && old == value) return;
        lock (_lines)
        {
            _values[key] = value;
            // The last line wins when a key is there twice.
            int at = _lines.FindLastIndex(l => l.TrimStart() is [not '#' and not ';', ..] t && t.IndexOf('=') is >= 0 and var eq && t[..eq].Trim() == key);
            if (at >= 0) _lines[at] = $"{key}={value}";
            else _lines.Add($"{key}={value}");
            _unsaved = _path != null;
        }
        Tell(key);
        // Dragging a slider sets many values a second; write once it stops.
        if (_path == null) return;
        _saver ??= new Timer(_ => Save());
        _saver.Change(500, Timeout.Infinite);
    }

    // Runs when the key's value changes, until it returns false.
    internal void Watch(string key, Func<bool> changed) => _watchers.Add((key, changed));

    void Tell(string key)
    {
        for (int i = _watchers.Count - 1; i >= 0; i--)
            if (_watchers[i].Key == key && !_watchers[i].Changed()) _watchers.RemoveAt(i);
    }

    // Reads the file again if something else has written it.
    void Reload()
    {
        _checked = Environment.TickCount64;
        var changed = new List<string>();
        lock (_lines)
        {
            DateTime written = File.GetLastWriteTimeUtc(_path!);
            if (_unsaved || written == _written) return;
            Config now;
            try
            {
                now = Parse(File.Exists(_path) ? File.ReadAllText(_path!) : "");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return;   // someone is writing it; next time
            }
            _written = written;
            foreach (string key in new HashSet<string>([.. _values.Keys, .. now._values.Keys]))
                if (_values.GetValueOrDefault(key) != now._values.GetValueOrDefault(key)) changed.Add(key);
            _values.Clear();
            foreach ((string key, string value) in now._values) _values[key] = value;
            _lines.Clear();
            _lines.AddRange(now._lines);
        }
        foreach (string key in changed) Tell(key);
    }

    void Save()
    {
        try
        {
            lock (_lines)
            {
                File.WriteAllText(_path + ".new", string.Join('\n', _lines).TrimStart('\n') + "\n");
                File.Move(_path + ".new", _path!, true);
                _written = File.GetLastWriteTimeUtc(_path!);
                _unsaved = false;
            }
        }
        catch (Exception e)
        {
            Log.Error($"saving {_path}", e);
        }
    }
}
