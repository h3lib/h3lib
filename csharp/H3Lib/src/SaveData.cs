using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;

namespace H3Lib;

// Your mod's own saved data: any C# class, with numbers, texts, lists, dictionaries and other classes in it,
// as a JSON file in ModData.Path. For simple settings, Config is easier.
//
//   class Progress
//   {
//       public int Kills { get; set; }                                   // { get; set; } is needed
//       public List<string> Found { get; set; } = new();
//       public Dictionary<string, float> BestTimes { get; set; } = new();
//   }
//
//   [JsonSerializable(typeof(Progress))]                                 // the build writes this class for you;
//   partial class MyJson : JsonSerializerContext { }                     // using System.Text.Json.Serialization;
//
//   static readonly SaveData<Progress> save = SaveData.Open("mymod.json", MyJson.Default.Progress);
//
//   save.Value.Kills++;
//   save.Save();
//
// With autosave: true it saves by itself, a few seconds after something in it has changed.
//
// A file is replaced as a whole, so a crash can't leave half of one. One that can't be read is kept under
// another name (mymod.broken.json) and you start with new data. The game's own saves are never touched.
//
// Open it from anywhere; use Value and Save from Unity's thread.
public static class SaveData
{
    static readonly Dictionary<string, object> opened = new();

    // file: a name in ModData.Path; it may have folders in it. The same file gives the same SaveData again.
    public static SaveData<T> Open<T>(string file, JsonTypeInfo<T> type, bool autosave = false) where T : class, new()
    {
        if (file.Length == 0 || Path.IsPathRooted(file) || file.Contains(':') || Array.IndexOf(file.Split('/', '\\'), "..") >= 0)
            throw new ArgumentException($"SaveData needs the name of a file in ModData, such as mymod.json, not '{file}'");
        if (type.Kind == JsonTypeInfoKind.Object && type.Properties.Count == 0)
            throw new ArgumentException($"nothing in {typeof(T).Name} would be saved: what it holds needs {{ get; set; }}, as in public int Kills {{ get; set; }}");
        string path = ModData.Combine(file);
        SaveData<T> data;
        lock (opened)
        {
            if (opened.TryGetValue(path, out object? known))
                data = known as SaveData<T> ?? throw new ArgumentException($"{file} is already open with another type");
            else opened[path] = data = new SaveData<T>(path, type);
        }
        if (autosave) data.StartAutosave();
        return data;
    }
}

public sealed class SaveData<T> where T : class, new()
{
    const int AutosaveMilliseconds = 5000;

    readonly JsonTypeInfo<T> _type;
    readonly object _writing = new();
    T _value;
    byte[] _saved = [];     // what is in the file, or on its way to it
    long _newest, _written; // which version that is, and the last one written
    bool _locked, _autosaves;
    volatile bool _failed;

    public string Path { get; }

    // The data. Change what is in it, or give it a new one to start over.
    public T Value
    {
        get => _value;
        set => _value = value ?? throw new ArgumentNullException(nameof(value));
    }

    internal SaveData(string path, JsonTypeInfo<T> type)
    {
        Path = path;
        _type = type;
        _value = Load() ?? new T();
        // So that autosave can tell when something changes. It writes nothing before that.
        if (_saved.Length == 0) _saved = Text() ?? [];
    }

    // Writes the file, now. False if that failed; the log says why.
    public bool Save()
    {
        byte[]? text = _locked ? null : Text();
        if (text == null) return false;
        if (!_failed && text.AsSpan().SequenceEqual(_saved) && File.Exists(Path)) return true;
        _saved = text;
        return Write(text, ++_newest);
    }

    internal void StartAutosave()
    {
        lock (_writing)
        {
            if (_autosaves) return;
            _autosaves = true;
        }
        long next = 0;
        GameLoop.EveryFrame(() =>
        {
            if (Environment.TickCount64 < next) return;
            next = Environment.TickCount64 + AutosaveMilliseconds;
            byte[]? text = Text();
            if (text == null || (!_failed && text.AsSpan().SequenceEqual(_saved))) return;
            _saved = text;
            long version = ++_newest;
            // Writing can take longer than a frame.
            ThreadPool.QueueUserWorkItem(_ => Write(text, version));
        });
    }

    // Null if it can't be made: a number that isn't one (NaN), or an object that holds itself.
    byte[]? Text()
    {
        try
        {
            using var made = new MemoryStream();
            using (var writer = new Utf8JsonWriter(made, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
                JsonSerializer.Serialize(writer, _value, _type);
            return made.ToArray();
        }
        catch (Exception e)
        {
            Complain($"saving {Path}", e);
            return null;
        }
    }

    bool Write(byte[] text, long version)
    {
        lock (_writing)
        {
            if (_locked) return false;
            if (version < _written) return true;   // a newer one was faster
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                using (FileStream file = File.Create(Path + ".new"))
                {
                    file.Write(text);
                    file.Flush(true);
                }
                File.Move(Path + ".new", Path, true);
                _written = version;
                _failed = false;
                return true;
            }
            catch (Exception e)
            {
                Complain($"saving {Path}", e);
                return false;
            }
        }
    }

    // Once until it works again: autosave would fill the log.
    void Complain(string what, Exception e)
    {
        if (!_failed) Log.Error(what, e);
        _failed = true;
    }

    T? Load()
    {
        byte[] text;
        try
        {
            if (!File.Exists(Path)) return null;
            text = File.ReadAllBytes(Path);
        }
        catch (Exception e)
        {
            // It may be fine, so it must not be replaced.
            Log.Error($"{Path} can't be opened; nothing will be saved this time", e);
            _locked = true;
            return null;
        }
        try
        {
            ReadOnlySpan<byte> json = text;
            if (json.StartsWith("\uFEFF"u8)) json = json[3..];   // some editors put that in front
            T value = JsonSerializer.Deserialize(json, _type) ?? throw new JsonException("there is nothing in it");
            _saved = text;
            return value;
        }
        catch (Exception e)
        {
            KeepBroken(e);
            return null;
        }
    }

    void KeepBroken(Exception why)
    {
        try
        {
            string aside = Aside(".broken");
            for (int i = 2; File.Exists(aside); i++) aside = Aside($".broken{i}");
            File.Move(Path, aside);
            Log.Error($"{Path} can't be read. It is kept as {aside}, and the data starts anew", why);
        }
        catch (Exception e)
        {
            Log.Error($"{Path} can't be read ({why.Message}) and can't be moved; nothing will be saved this time", e);
            _locked = true;
        }
    }

    string Aside(string mark) => System.IO.Path.ChangeExtension(Path, null) + mark + System.IO.Path.GetExtension(Path);
}
