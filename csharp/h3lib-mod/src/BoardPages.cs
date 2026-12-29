using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using UnityEngine = H3Game.UnityEngine;

namespace H3Lib;

// What is on Hub Board: the player's own pages, the mods, the pages of mods, and two for who makes mods.
//
// The player's own are in board.txt, if there is one, and saved changes show at once:
//
//   // A line like this one is left out.
//   start: 2                   before the first page: shows page 2 first (1 is the game's own)
//   turn: 5                    goes on every 5 seconds
//   # My page                  starts a page
//   Write <b>anything</b> here.
//   picture: name.png          fills the page with a picture from the folder "board" next to this file
static class BoardPages
{
    static readonly string file = ModData.Combine("board.txt");
    static DateTime read;
    static List<ModPage> own = [], debug = [];
    static readonly ModPage mods = new("Mods") { Live = Mods };
    public static int Start { get; private set; } = 1;
    public static float Turn { get; private set; }
    static readonly Queue<string> errors = new();

    // Whether board.txt has changed since the last time.
    public static bool Changed()
    {
        DateTime written = File.Exists(file) ? File.GetLastWriteTimeUtc(file) : default;
        if (written == read) return false;
        read = written;
        own = Parse(written == default ? [] : File.ReadAllLines(file));
        return true;
    }

    public static List<ModPage> All() => [.. own, mods, .. ModPages.All, .. debug];

    static List<ModPage> Parse(string[] lines)
    {
        List<ModPage> pages = [];
        List<string> text = [];
        string? title = null, picture = null;
        (Start, Turn) = (1, 0);
        void End()
        {
            if (title != null) pages.Add(new ModPage(title) { Text = string.Join("\n", text).Trim(), Picture = picture });
            text.Clear();
            picture = null;
        }
        foreach (string line in lines)
        {
            if (line.StartsWith("//")) continue;
            if (title == null && line.StartsWith("start:")) Start = int.TryParse(line[6..], out int n) ? n : 1;
            if (title == null && line.StartsWith("turn:")) Turn = float.TryParse(line[5..], out float t) ? t : 0;
            if (line.StartsWith("# "))
            {
                End();
                title = line[2..].Trim();
            }
            else if (line.StartsWith("picture:")) picture = ModData.Combine("board/" + Path.GetFileName(line[8..].Trim()));
            else text.Add(line);
        }
        End();
        return pages;
    }

    // --- mods --------------------------------------------------------------------------------------

    static string? modsNow;

    // The files don't change while the game runs, except that MODR switches mods off, which counts from the next start.
    static string Mods() => modsNow ??= ListMods();

    static string ListMods()
    {
        List<string> lines = [];
        if (H3LibInfo.WrongGame != "") lines.Add($"{Orange}H3Lib {H3LibInfo.Version} was made for game {H3LibInfo.MadeFor}, and this is {H3LibInfo.Game}. Something may not work.</color>\n");
        HashSet<string> told = [], files = [];
        string folder = ModData.Combine("Mods");
        foreach (string mod in Directory.Exists(folder) ? Directory.GetDirectories(folder).Order().ToArray() : [])
        {
            string id = Path.GetFileName(mod), name = id, version = "";
            string[] parts = [];
            try
            {
                using JsonDocument info = JsonDocument.Parse(File.ReadAllText(Path.Combine(mod, "mod.json")));
                string Get(string key) => info.RootElement.TryGetProperty(key, out JsonElement v) ? v.ToString() : "";
                (id, name, version) = (Get("id"), Get("name"), Get("version"));
                if (info.RootElement.TryGetProperty("modFiles", out JsonElement f)) parts = [.. f.EnumerateArray().Select(e => e.ToString())];
            }
            catch (Exception)
            {
                // Its folder's name will do.
            }
            files.UnionWith(parts);
            bool on = parts.Length == 0 || parts.Any(Loaded);
            string line = $"<b>{VendoText.Plain(name)}</b>  {VendoText.Plain(version)}";
            lines.Add(on ? line : $"<color=#777777>{line}  off</color>");
            if (SharedHost.Problems.TryGetValue(id, out string? problem)) lines.Add(Problem(problem));
            told.Add(id);
        }
        // Put there by hand, or by a mod manager that has no such folder.
        foreach (string so in LoadFolders.Where(Directory.Exists).SelectMany(f => Directory.GetFiles(f, "lib*.so")).Select(f => Path.GetFileName(f)).Order())
        {
            string id = so[3..^3];
            if (files.Contains(so) || !told.Add(id)) continue;
            lines.Add($"<b>{VendoText.Plain(id)}</b>");
            if (SharedHost.Problems.TryGetValue(id, out string? problem)) lines.Add(Problem(problem));
        }
        // Condiment and the PC have neither of those folders.
        if (told.Add("h3lib")) lines.Add($"<b>H3Lib</b>  {H3LibInfo.Version}");
        foreach (Mod mod in SharedHost.Running.Where(m => told.Add(m.Id))) lines.Add($"<b>{VendoText.Plain(mod.Id)}</b>  {VendoText.Plain(mod.Version)}");
        foreach ((string id, string problem) in SharedHost.Problems.Where(p => !told.Contains(p.Key))) lines.Add($"<b>{VendoText.Plain(id)}</b>\n{Problem(problem)}");
        lines.Add("\n<size=60%><color=#777777>hub_board=off in h3lib.cfg turns these pages off.</color></size>");
        return string.Join("\n", lines);
    }

    const string Orange = "<color=#ff8800>";
    static readonly string[] LoadFolders = [ModData.Combine("Modloader/early_mods"), ModData.Combine("Modloader/mods")];

    static bool Loaded(string file) => LoadFolders.Any(f => File.Exists(Path.Combine(f, file)));
    static string Problem(string text) => $"{Orange}{VendoText.Plain(text)}</color>";

    // --- for who makes mods ------------------------------------------------------------------------

    public static void Debug()
    {
        Listen();
        debug =
        [
            new("Numbers") { Live = Numbers },
            new("Errors") { Live = () => errors.Count == 0 ? "None yet." : string.Join("\n", errors.Reverse()) },
        ];
    }

    static (int Frame, float Time) last;

    static string Numbers()
    {
        (int Frame, float Time) now = (UnityEngine.Time.frameCount, UnityEngine.Time.realtimeSinceStartup);
        float fps = now.Time - last.Time is > 0 and < 2 ? (now.Frame - last.Frame) / (now.Time - last.Time) : 0;
        last = now;
        return string.Join("\n",
            $"<b>{(fps == 0 ? "?" : fps.ToString("0"))}</b> frames a second",
            $"You are at <b>{GamePlayer.Position}</b>",
            $"Health <b>{GamePlayer.Health:0}</b>",
            $"Sosigs <b>{GameSosigs.All.Count()}</b>",
            $"Guns <b>{GameObjects.All<H3Game.Footlong.FirearmBase>().Length}</b>",
            $"Memory of the C# mods <b>{GC.GetTotalMemory(false) / 1048576f:0.0} MB</b>",
            $"Game running for <b>{TimeSpan.FromSeconds(now.Time):h\\:mm\\:ss}</b>");
    }

    // The game's own errors and those of mods that go through Unity's log. The same one twice in a row counts once.
    static void Listen()
    {
        string? last = null;
        UnityEngine.Application.ListenLogMessageReceived((text, _, type) =>
        {
            if (type is not (UnityEngine.LogType.Error or UnityEngine.LogType.Exception) || text == null || text == last) return;
            last = text;
            string first = text.Split('\n')[0];
            errors.Enqueue("• " + VendoText.Plain(first.Length > 110 ? first[..110] + "..." : first));
            while (errors.Count > 9) errors.Dequeue();
        });
    }
}
