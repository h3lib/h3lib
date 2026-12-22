using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using H3Lib;

namespace ModrCs;

// A mod with a manifest in <ModData>/Mods, or a loose .so that no manifest names (Id is then empty).
public sealed record InstalledMod(string Id, string Name, string Version, string Author, IReadOnlyList<string> Files)
{
    public string Key => Id.Length > 0 ? Id : Name;
    public bool On => Files.Any(ModFolder.IsLoaded);
}

// The mod folders. The loader starts every .so in Modloader/early_mods and Modloader/mods; a mod is
// turned off by moving its files to Modloader/off/<same folder>, and back on by moving them back.
static class ModFolder
{
    static readonly string[] LoadFolders = ["early_mods", "mods"];
    static readonly JsonDocumentOptions Lenient = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    static string Loaded(string folder, string file = "") => ModData.Combine($"Modloader/{folder}/{file}");
    static string Off(string folder, string file = "") => ModData.Combine($"Modloader/off/{folder}/{file}");

    public static bool IsLoaded(string file) => LoadFolders.Any(f => File.Exists(Loaded(f, file)));

    public static void Set(InstalledMod mod, bool on)
    {
        foreach (string folder in LoadFolders)
            foreach (string file in mod.Files)
            {
                string from = on ? Off(folder, file) : Loaded(folder, file);
                string to = on ? Loaded(folder, file) : Off(folder, file);
                if (!File.Exists(from)) continue;
                // Installed again while it was off: the installed file is the newer one.
                if (on && File.Exists(to)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Move(from, to, true);
            }
        if (mod.On != on) throw new IOException($"{mod.Key} is still {(mod.On ? "on" : "off")}: its files {string.Join(", ", mod.Files)} were not found");
    }

    public static List<InstalledMod> List()
    {
        var mods = new List<InstalledMod>();
        foreach (string dir in Names(Directory.GetDirectories, ModData.Combine("Mods")))
        {
            string manifest = ModData.Combine($"Mods/{dir}/mod.json");
            if (File.Exists(manifest)) mods.Add(Read(dir, manifest));
        }
        var described = mods.SelectMany(m => m.Files).ToHashSet();
        IEnumerable<string> loose = LoadFolders
            .SelectMany(f => Names(Directory.GetFiles, Loaded(f)).Concat(Names(Directory.GetFiles, Off(f))))
            .Where(f => f.EndsWith(".so", StringComparison.Ordinal) && !described.Contains(f))
            .Distinct();
        mods.AddRange(loose.Select(f => new InstalledMod("", f, "", "", [f])));
        return mods;
    }

    static InstalledMod Read(string dir, string manifest)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(manifest), Lenient);
            JsonElement root = doc.RootElement;
            string name = Text(root, "name"), id = Text(root, "id");
            // File names only: a manifest must not be able to make us move files elsewhere.
            string[] files = [.. Strings(root, "modFiles").Concat(Strings(root, "lateModFiles"))
                .Where(f => f.Length > 0 && f is not "." and not ".." && Path.GetFileName(f) == f)];
            return new InstalledMod(id.Length > 0 ? id : dir, name.Length > 0 ? name : dir, Text(root, "version"), Text(root, "author"), files);
        }
        catch (Exception e) when (e is JsonException or IOException or InvalidOperationException)
        {
            Log.Error($"reading {manifest}", e);
            return new InstalledMod(dir, dir, "", "", []);   // still listed, but can't be switched
        }
    }

    // Names (not paths) in a folder, sorted; none if it isn't there.
    static IEnumerable<string> Names(Func<string, string[]> list, string path) =>
        Directory.Exists(path) ? list(path).Select(p => Path.GetFileName(p)).Order(StringComparer.OrdinalIgnoreCase) : [];

    static string Text(JsonElement root, string key) =>
        root.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    static IEnumerable<string> Strings(JsonElement root, string key) =>
        root.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!)
            : [];
}
