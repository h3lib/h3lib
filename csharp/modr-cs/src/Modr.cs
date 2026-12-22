using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using static H3Lib.VendoText;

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

    static readonly Color night = new(0.075f, 0.04f, 0.13f), card = new(0.17f, 0.1f, 0.28f), changedCard = new(0.36f, 0.24f, 0.06f),
        green = new(0.2f, 0.75f, 0.35f), grey = new(0.4f, 0.37f, 0.46f);

    const string Soft = "#B9A6DC", Amber = "#FFC857";

    readonly List<(InstalledMod Mod, VendoGroup Card, VendoButton Switch, VendoText Text)> _rows = [];
    VendoText _count = null!, _note = null!;

    public ModrApp() : base("MODR", new Color(0.45f, 0.22f, 0.78f)) { }

    protected override void Build(VendoPage page)
    {
        page.Background = night;
        _count = page.Text("", 24);
        _note = page.Text("", 13);
        foreach (InstalledMod mod in ModFolder.List())
        {
            VendoGroup row = page.Card(card);
            VendoButton button = row.Button("", () => Flip(mod), 74, 34);
            button.TextSize = 17;
            // Turning MODR off here would leave no way to turn it back on.
            button.Enabled = mod.Id != Modr.OwnId && mod.Files.Count > 0;
            _rows.Add((mod, row, button, row.Text("", 17)));
        }
        if (_rows.Count == 0) page.Text($"No mods found in {ModData.Path}", 13);
        page.Text($"<color={Soft}>MODR {Modr.OwnVersion}</color>", 10);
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
        int running = 0;
        bool restart = false;
        foreach ((InstalledMod mod, VendoGroup row, VendoButton button, VendoText text) in _rows)
        {
            bool on = mod.On, changed = on != Modr.Running.Contains(mod.Key);
            if (on) running++;
            restart |= changed;
            row.Background = changed ? changedCard : card;
            button.Label = on ? "<b>ON</b>" : "OFF";
            button.Color = on ? green : grey;
            string about = string.Join("  ", new[] { mod.Version.Length > 0 ? "v" + Plain(mod.Version) : "", mod.Author.Length > 0 ? "by " + Plain(mod.Author) : "" }.Where(t => t.Length > 0));
            text.Text = $"<b>{Plain(mod.Name)}</b>"
                + (changed ? $"\n<size=12><color={Amber}>{(on ? "on" : "off")} after a restart</color></size>"
                    : about.Length > 0 ? $"\n<size=12><color={Soft}>{about}</color></size>" : "");
        }
        _count.Text = $"<b>MODR</b>  <size=15><color={Soft}>{running} of {_rows.Count} mods on</color></size>";
        _note.Text = restart
            ? $"<color={Amber}><b>Restart the game for your changes to work.</b></color>"
            : $"<color={Soft}>Press ON or OFF to switch a mod. It works after a restart.</color>";
    }
}
