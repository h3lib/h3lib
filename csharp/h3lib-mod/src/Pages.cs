using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using H3Lib;
using UnityEngine = H3Game.UnityEngine;

namespace HubBoard;

// Picture: a file to fill the page with instead of the text. Live: text that is asked for again every half second.
sealed record Page(string Title, string Text = "", string? Picture = null, Func<string>? Live = null);

// The pages of board.txt, and those the mod makes itself.
static class Pages
{
    static readonly string file = ModData.Combine("board.txt");
    static DateTime read;
    static List<Page> own = [];
    public static int Start { get; private set; } = 1;
    public static float Turn { get; private set; }
    static readonly Queue<string> errors = new();

    const string Example = """
        // Pages for the hub's right board. Saved changes show at once.
        // "# " starts a page. Tags such as <b>, <color=#ff8800> and <size=60%> work.
        // "start: 2" before the first page shows page 2 first (1 is the game's own), "turn: 5" goes on every 5 seconds.
        // "picture: name.png" fills the page with a picture from the folder "board" next to this file.

        # My page
        Write <b>anything</b> here.
        """;

    // Whether board.txt has changed since the last time.
    public static bool Changed()
    {
        if (!File.Exists(file)) File.WriteAllText(file, Example);
        DateTime written = File.GetLastWriteTimeUtc(file);
        if (written == read) return false;
        read = written;
        own = Parse(File.ReadAllLines(file));
        return true;
    }

    public static List<Page> All() =>
    [
        .. own,
        new("Mods", Live: Mods),
        new("Numbers", Live: Numbers),
        new("Errors", Live: () => errors.Count == 0 ? "None yet." : string.Join("\n", errors.Reverse())),
    ];

    static List<Page> Parse(string[] lines)
    {
        List<Page> pages = [];
        List<string> text = [];
        string? title = null, picture = null;
        (Start, Turn) = (1, 0);
        void End()
        {
            if (title != null) pages.Add(new Page(title, string.Join("\n", text).Trim(), picture));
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

    static string Mods()
    {
        string folder = ModData.Combine("Mods");
        if (!Directory.Exists(folder)) return "No mods folder.";
        return string.Join("\n", Directory.GetDirectories(folder).Order().Select(mod =>
        {
            try
            {
                using JsonDocument info = JsonDocument.Parse(File.ReadAllText(Path.Combine(mod, "mod.json")));
                string Get(string key) => info.RootElement.TryGetProperty(key, out JsonElement v) ? v.ToString() : "?";
                return $"<b>{VendoText.Plain(Get("name"))}</b>  {VendoText.Plain(Get("version"))}";
            }
            catch (Exception)
            {
                return VendoText.Plain(Path.GetFileName(mod));
            }
        }));
    }

    static float Fps;

    public static void Frame()
    {
        float took = UnityEngine.Time.unscaledDeltaTime;
        if (took > 0) Fps = Fps == 0 ? 1 / took : Fps + (1 / took - Fps) * 0.05f;
    }

    static string Numbers() => string.Join("\n",
        $"<b>{Fps:0}</b> frames a second",
        $"You are at <b>{GamePlayer.Position}</b>",
        $"Health <b>{GamePlayer.Health:0}</b>",
        $"Sosigs <b>{GameSosigs.All.Count()}</b>",
        $"Guns <b>{GameObjects.All<H3Game.Footlong.FirearmBase>().Length}</b>",
        $"Memory of the C# mods <b>{GC.GetTotalMemory(false) / 1048576f:0.0} MB</b>",
        $"Game running for <b>{TimeSpan.FromSeconds(UnityEngine.Time.realtimeSinceStartup):h\\:mm\\:ss}</b>");

    // The game's own errors and those of mods that go through Unity's log. The same one twice in a row counts once.
    public static void Listen()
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
