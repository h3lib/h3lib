using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using H3Lib;
using H3Lib.Unity;
using static H3Lib.VendoText;

namespace Tweakr;

// TWEAKR: a vendo app that changes the settings files (<ModData>/*.cfg) of the other mods.
public sealed class TweakrMod : Mod
{
    protected override void OnLoad() => VendoApp.Register<TweakrApp>();
}

public sealed class TweakrApp : VendoApp
{
    const string Gray = "<color=#AAAAAA>";

    // Every vendo's app, so that a change made on one shows on the others.
    static readonly List<TweakrApp> all = [];

    // A file's controls, and the values they show (null: not known).
    sealed record FilePage(CfgFile File, Action<Setting>[] Show, string?[] Shown);

    readonly List<FilePage> _files = [];
    readonly List<Action> _describe = [];   // writes the text beside each control

    public TweakrApp() : base("TWEAKR", new Color(0.10f, 0.52f, 0.50f)) { }

    protected override void Build(VendoPage page)
    {
        var clock = Stopwatch.StartNew();
        page.Title("Mod settings");
        VendoText none = page.Text("None of your mods has a settings file yet. Most make one the first time they run.");
        int count = 0;
        foreach (string path in Directory.GetFiles(ModData.Path, "*.cfg").Order(StringComparer.OrdinalIgnoreCase))
        {
            var file = new CfgFile(path);
            if (file.Name.Equals(Name, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                List<Setting> settings = file.Read();
                if (settings.Count == 0) continue;
                VendoPage own = SettingsPage(file, settings);
                own.Shown += () => Refresh(file);   // the mod may have changed it
                VendoGroup row = page.Row();
                row.Button("Open", () => Show(own), 60);
                row.Text($"<b>{Plain(ModName(file.Name))}</b>  {Gray}{Plain(file.Name)}.cfg, {settings.Count} {(settings.Count == 1 ? "setting" : "settings")}</color>");
                count++;
            }
            catch (Exception e)
            {
                Log.Error($"reading {path}", e);   // the other mods' files still get a page
            }
        }
        none.Visible = count == 0;
        page.Toggle("Descriptions", "descriptions", true, _ => { foreach (TweakrApp app in Living()) app.Describe(); });
        all.RemoveAll(a => !a.Alive);
        all.Add(this);
        Log.Info($"{count} settings files, built in {clock.ElapsedMilliseconds} ms");
    }

    static IEnumerable<TweakrApp> Living() => all.Where(a => a.Alive);

    void Describe()
    {
        foreach (Action write in _describe) write();
    }

    // --- one mod's settings ----------------------------------------------------------------------

    VendoPage SettingsPage(CfgFile file, List<Setting> settings)
    {
        VendoPage page = NewPage(ModName(file.Name));
        page.Text($"{Gray}Changes are saved right away. Some mods only notice them after a restart.</color>");
        var show = new List<Action<Setting>>();
        foreach (Setting s in settings) show.Add(AddSetting(page, file, s));
        _files.Add(new FilePage(file, [.. show], [.. settings.Select(s => s.Value)]));
        return page;
    }

    // Adds a control and gives back what updates it.
    Action<Setting> AddSetting(VendoPage page, CfgFile file, Setting s)
    {
        void Set(Func<Setting, string> change) => Change(file, s.Key, change);
        VendoGroup row = page.Row();
        string name = $"<b>{Plain(s.Label)}</b>";
        Action<Setting> show;
        switch (s.Kind)
        {
            case Kind.Switch:
                VendoButton onOff = row.Button("", () => Set(now => now.Flipped), 48);
                show = now => onOff.Label = now.On ? "<color=#7CFC7C>ON</color>" : $"{Gray}OFF</color>";
                break;

            case Kind.Choice:
                string[] options = [.. s.Options];
                VendoChoice choice = row.Choice(s.Label, options, 0, i => Set(_ => options[i]));
                show = now => choice.Index = Math.Max(0, Array.IndexOf(options, now.Value));
                name = "";   // it is on the control
                break;

            case Kind.Range:
                VendoSlider slider = null!;
                slider = row.Slider(s.Label, s.ZeroOr ? 0 : s.Min, s.Max, s.Min, v =>
                {
                    int snapped = s.Snap(v);
                    slider.Value = snapped;
                    Set(_ => snapped.ToString(CultureInfo.InvariantCulture));
                }, whole: true);
                show = now => { if (int.TryParse(now.Value, out int v)) slider.Value = v; };
                name = "";
                break;

            case Kind.Number:
                row.Button("-", () => Set(now => now.Stepped(-1)), 24);
                row.Button("+", () => Set(now => now.Stepped(1)), 24);
                string label = name;
                show = now => name = $"{label}: {Plain(now.Value)}";
                break;

            default:
                // The value isn't shown: it may be a name, an address or a password.
                row.Button("Change", () => AskText($"New {s.Label}", "", typed => { if (typed.Trim().Length > 0) Set(_ => typed.Trim()); }, 200), 60);
                name += $"  {Gray}text, hidden here</color>";
                show = _ => { };
                break;
        }

        VendoText text = row.Text("");
        void Write()
        {
            string note = s.Comment.Length > 0 && Settings.GetBool("descriptions", true) ? $"<size=70%>{Gray}{Plain(s.Comment)}</color></size>" : "";
            text.Text = name.Length > 0 && note.Length > 0 ? name + "\n" + note : name + note;
        }
        _describe.Add(Write);
        if (s.Kind == Kind.Number)
        {
            Action<Setting> value = show;
            show = now => { value(now); Write(); };
        }
        show(s);
        Write();
        return show;
    }

    static void Change(CfgFile file, string key, Func<Setting, string> change)
    {
        try
        {
            Setting? now = file.Read().LastOrDefault(s => s.Key == key);
            if (now == null) throw new InvalidDataException($"{file.Name}.cfg no longer has {key}");
            string value = change(now);
            if (value == now.Value) return;
            file.Set(key, value);
            bool known = now.Kind is Kind.Switch or Kind.Choice or Kind.Range or Kind.Number;
            Log.Info($"{file.Name}: {key} = {(known ? value : "(hidden)")}");   // a text may be a password
            foreach (TweakrApp app in Living()) app.Refresh(file);
        }
        catch
        {
            foreach (TweakrApp app in Living()) app.Refresh(file, all: true);   // puts the control back
            throw;
        }
    }

    // Shows what the file says now.
    void Refresh(CfgFile file, bool all = false)
    {
        FilePage page = _files.First(f => f.File.Name == file.Name);
        List<Setting> now = file.Read();
        // A mod that rewrote its file with other settings gets a new page when the vendo next starts.
        if (now.Count != page.Show.Length) return;
        for (int i = 0; i < now.Count; i++)
        {
            if (!all && page.Shown[i] == now[i].Value) continue;
            page.Shown[i] = now[i].Value;
            page.Show[i](now[i]);
        }
    }

    // --- names -----------------------------------------------------------------------------------

    // The name in the manifest of the mod whose id is the file's name, else the file's name.
    static string ModName(string id)
    {
        try
        {
            string manifest = ModData.Combine($"Mods/{id}/mod.json");
            if (!File.Exists(manifest)) return id;
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(manifest), new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            return doc.RootElement.GetProperty("name").GetString() ?? id;
        }
        catch (Exception e)
        {
            Log.Warn($"no name for {id}: {e.Message}");
            return id;
        }
    }
}
