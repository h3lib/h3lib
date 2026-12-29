using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Serialization;
using H3Lib;

namespace AppTest;

class Best
{
    public string Gun { get; set; } = "";
    public float Seconds { get; set; }
}

class Progress
{
    public int Kills { get; set; }
    public List<string> Found { get; set; } = new();
    public Dictionary<string, Best> Times { get; set; } = new();
}

class OnlyFields
{
    public int Kills = 1;
}

[JsonSerializable(typeof(Progress))]
[JsonSerializable(typeof(OnlyFields))]
partial class SavingJson : JsonSerializerContext { }

// SaveData, in a folder of its own that is removed afterwards.
static class Saving
{
    public static void Run(Action<string, bool> check)
    {
        string folder = ModData.Combine("apptest-save");
        if (Directory.Exists(folder)) Directory.Delete(folder, true);

        SaveData<Progress> first = SaveData.Open("apptest-save/one.json", SavingJson.Default.Progress);
        check("no file until something is saved", !Directory.Exists(folder) && first.Value.Kills == 0);
        first.Value.Kills = 3;
        first.Value.Found.Add("Käse <3>");
        first.Value.Times["range"] = new Best { Gun = "AK74", Seconds = 12.5f };
        check("saved", first.Save() && File.Exists(first.Path) && !File.Exists(first.Path + ".new"));
        Log.Info(File.ReadAllText(first.Path));
        check("opened again: the same one", SaveData.Open("apptest-save/one.json", SavingJson.Default.Progress) == first);

        File.Copy(first.Path, folder + "/two.json");
        SaveData<Progress> two = SaveData.Open("apptest-save/two.json", SavingJson.Default.Progress, autosave: true);
        check($"read: {two.Value.Kills}, {string.Join(", ", two.Value.Found)}, {two.Value.Times["range"].Seconds}",
            two.Value.Kills == 3 && two.Value.Found[0] == "Käse <3>" && two.Value.Times["range"] is { Gun: "AK74", Seconds: 12.5f });

        File.WriteAllText(folder + "/three.json", "{ \"Kills\": 3, \"Fou");
        SaveData<Progress> three = SaveData.Open("apptest-save/three.json", SavingJson.Default.Progress);
        check("a broken file is kept aside", three.Value.Kills == 0 && File.ReadAllText(folder + "/three.broken.json").EndsWith("Fou") && !File.Exists(three.Path));
        check("and a new one can be saved", three.Save() && File.Exists(three.Path));
        string before = File.ReadAllText(three.Path);
        three.Value.Times["bad"] = new Best { Seconds = float.NaN };
        check("what can't be saved leaves the file as it was", !three.Save() && File.ReadAllText(three.Path) == before);

        // From 8192 characters .NET asks for room first, with a function that Venture doesn't have: the game stopped.
        File.WriteAllText(folder + "/long.txt", new string('x', 100000));
        check("a long text", new FileInfo(folder + "/long.txt").Length == 100000);

        check("a name outside ModData", Throws(() => SaveData.Open("../files/save.json", SavingJson.Default.Progress)));
        check("a class with fields only", Throws(() => SaveData.Open("apptest-save/four.json", SavingJson.Default.OnlyFields)));

        two.Value.Kills = 4;
        long start = Environment.TickCount64;
        GameTimer? look = null;
        look = GameLoop.Every(0.25f, () =>
        {
            bool saved = File.ReadAllText(two.Path).Contains("\"Kills\": 4");
            if (!saved && Environment.TickCount64 - start < 8000) return;
            look!.Stop();
            check($"saved by itself after {(Environment.TickCount64 - start) / 1000f:0.0} s", saved);
            Directory.Delete(folder, true);
        });
    }

    static bool Throws(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (ArgumentException e)
        {
            Log.Info($"as it should: {e.Message}");
            return true;
        }
    }
}
