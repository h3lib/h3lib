using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using H3Lib;

namespace ModrCs;

// The page's text: every mod with a manifest in <ModData>/Mods, ON if one of its files is in
// Modloader/early_mods or Modloader/mods, then loaded files that no manifest names.
static class ModList
{
    static readonly JsonDocumentOptions Lenient = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    public static string Build(string modrVersion)
    {
        List<string> loaded =
        [
            .. Names(Directory.GetFiles, "Modloader/early_mods").Where(f => f.EndsWith(".so", StringComparison.Ordinal)),
            .. Names(Directory.GetFiles, "Modloader/mods").Where(f => f.EndsWith(".so", StringComparison.Ordinal)),
        ];
        var described = new HashSet<string>();
        var text = new StringBuilder("<size=140%><b>Installed mods</b></size>\n\n");
        int count = 0;

        foreach (string dir in Names(Directory.GetDirectories, "Mods"))
        {
            string manifest = ModData.Combine($"Mods/{dir}/mod.json");
            if (!File.Exists(manifest)) continue;
            string name = "", version = "", author = "";
            string[] files = [];
            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(manifest), Lenient);
                JsonElement root = doc.RootElement;
                name = Text(root, "name");
                version = Text(root, "version");
                author = Text(root, "author");
                files = [.. Strings(root, "modFiles"), .. Strings(root, "lateModFiles")];
            }
            catch (Exception e) when (e is JsonException or IOException or InvalidOperationException)
            {
                Log.Error($"reading {manifest}", e);   // still listed, by its folder name
            }
            described.UnionWith(files);
            text.Append(files.Any(loaded.Contains) ? "<color=#7CFC7C>ON </color> " : "<color=#888888>OFF</color> ");
            text.Append($"<b>{Escape(name.Length == 0 ? dir : name)}</b>");
            if (version.Length > 0) text.Append($"  v{Escape(version)}");
            if (author.Length > 0) text.Append($"  <color=#AAAAAA>by {Escape(author)}</color>");
            text.Append('\n');
            count++;
        }

        foreach (string file in loaded.Where(f => !described.Contains(f)))
        {
            text.Append($"<color=#7CFC7C>ON </color> {Escape(file)}  <color=#AAAAAA>(no mod.json)</color>\n");
            count++;
        }
        if (count == 0) text.Append($"No mods found in {ModData.Path}\n");
        return text.Append($"\n<color=#AAAAAA>MODR {modrVersion}</color>").ToString();
    }

    // Names (not paths) in a folder under ModData; none if it isn't there.
    static IEnumerable<string> Names(Func<string, string[]> list, string relative)
    {
        string path = ModData.Combine(relative);
        return Directory.Exists(path) ? list(path).Select(p => Path.GetFileName(p)) : [];
    }

    static string Text(JsonElement root, string key) =>
        root.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    static IEnumerable<string> Strings(JsonElement root, string key) =>
        root.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!)
            : [];

    // Keeps TextMeshPro from reading a mod's text as rich-text tags.
    static string Escape(string s) => s.Replace("<", "<noparse><</noparse>");
}
