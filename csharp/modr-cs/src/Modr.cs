using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;

namespace ModrCs;

// MODR in C#: a vendo app that lists the installed mods and turns them on and off.
public sealed class Modr : Mod
{
    public static string OwnId { get; private set; } = "";
    public static string OwnVersion { get; private set; } = "";

    // Which mods the running game started with, by InstalledMod.Key.
    public static HashSet<string> Running { get; private set; } = [];

    protected override void OnLoad()
    {
        OwnId = Id;
        OwnVersion = Version;
        List<InstalledMod> mods = ModFolder.List();
        Running = mods.Where(m => m.On).Select(m => m.Key).ToHashSet();
        Log.Info($"{mods.Count} mods, on: {string.Join(", ", Running)}");
        VendoApp.Register<ModrApp>();
    }
}

public sealed class ModrApp : VendoApp
{
    // Every vendo's app, so that a switch flipped on one shows on the others.
    static readonly List<ModrApp> all = [];

    readonly List<(InstalledMod Mod, VendoButton Switch, VendoText Text)> _rows = [];
    VendoText _note = null!;

    public ModrApp() : base("MODR", new Color(0.45f, 0.22f, 0.78f)) { }

    protected override void Build(VendoPage page)
    {
        page.Title("Installed mods");
        _note = page.Text("");
        foreach (InstalledMod mod in ModFolder.List())
        {
            VendoGroup row = page.Row();
            VendoButton button = row.Button("", () => Flip(mod), 48);
            // Turning MODR off here would leave no way to turn it back on.
            button.Enabled = mod.Id != Modr.OwnId && mod.Files.Count > 0;
            _rows.Add((mod, button, row.Text("")));
        }
        if (_rows.Count == 0) page.Text($"No mods found in {ModData.Path}");
        page.Text($"<color=#AAAAAA>MODR {Modr.OwnVersion}</color>", 8);
        all.RemoveAll(a => !a.Alive);
        all.Add(this);
        page.Shown += Refresh;
        Refresh();
    }

    static void Flip(InstalledMod mod)
    {
        bool on = !mod.On;
        try
        {
            ModFolder.Set(mod, on);
            Log.Info($"{mod.Key} turned {(on ? "on" : "off")}");
        }
        finally
        {
            foreach (ModrApp app in all.Where(a => a.Alive)) app.Refresh();
        }
    }

    // Shows what is in the folders now.
    void Refresh()
    {
        bool restart = false;
        foreach ((InstalledMod mod, VendoButton button, VendoText text) in _rows)
        {
            bool on = mod.On, changed = on != Modr.Running.Contains(mod.Key);
            restart |= changed;
            button.Label = on ? "<color=#7CFC7C>ON</color>" : "<color=#AAAAAA>OFF</color>";
            text.Text = $"<b>{Plain(mod.Name)}</b>"
                + (mod.Version.Length > 0 ? $"  v{Plain(mod.Version)}" : "")
                + (mod.Author.Length > 0 ? $"  <color=#AAAAAA>by {Plain(mod.Author)}</color>" : "")
                + (changed ? $"  <color=#FFC857>{(on ? "on" : "off")} after a restart</color>" : "");
        }
        _note.Text = restart
            ? "<color=#FFC857>Restart the game for your changes to work.</color>"
            : "Press ON or OFF to switch a mod. Changes work after a restart.";
    }

    // Keeps TextMeshPro from reading a mod's text as rich-text tags.
    static string Plain(string s) => s.Replace("<", "<noparse><</noparse>");
}
