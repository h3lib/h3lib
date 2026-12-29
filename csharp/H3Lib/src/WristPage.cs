using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using H3Game.Footlong.SharedUI;
using H3Game.TMPro;
using H3Lib.Unity;
using GameUI = H3Game.UnityEngine.UI;
using Math = System.Math;
using UnityEngine = H3Game.UnityEngine;

namespace H3Lib;

// A page of settings on the wrist menu. The player opens it with its button at the top of the Mods page, in every scene.
//
//   WristPage page = WristMenu.Page("My Mod");
//   page.Text("Changes are saved at once.");
//   WristSwitch low = page.Switch("Low gravity", "low", false);
//   WristNumber pull = page.Number("Gravity", 0, 2, "gravity", 1, v => ..., step: 0.1f);
//   pull.ShownWhen = () => low.Value;
//   page.Choice("Speed", ["Slow", "Normal", "Fast"], "speed", "Normal");
//   page.Button("Start over", () => ...);
//
// Rows stand under each other in the order you add them. Add them once, OnLoad is fine. Those with a key save themselves in
// <ModData>/<mod id>.cfg, and follow that file when it changes. Your function runs on Unity's thread. New in 0.17.
public sealed class WristPage
{
    readonly object adding = new();
    readonly ModIdentity mod;
    readonly string? file;

    internal readonly WristButton Opener;
    internal volatile WristItem[] Items = [];
    internal GcHandle? Placed, Rows;

    internal WristPage(string title, ModIdentity mod, string? file)
    {
        Title = title;
        this.mod = mod;
        this.file = file;
        Opener = new WristButton(title, () => Show(true)) { OpensPage = true };
    }

    public string Title { get; }
    internal string Name => $"H3Lib page {mod.Id} {Title}";

    // Without its button the player can't get to the page.
    public bool Visible { get => Opener.Visible; set => Opener.Visible = value; }

    // --- rows ------------------------------------------------------------------------------------------

    // TextMeshPro rich text; see VendoText.Plain for text from elsewhere. Long text wraps.
    public WristText Text(string text) => Add(new WristText(text, null, false));

    // Asked again twice a second while the player can see it.
    public WristText Text(Func<string> text) => Add(new WristText("", text, false));

    // A line above the rows that belong together.
    public WristText Heading(string text) => Add(new WristText(text, null, true));

    public WristButton Button(string label, Action onClick) => Add(new WristButton(label, onClick));

    public WristSwitch Switch(string label, bool value, Action<bool>? onChange = null) => Add(new WristSwitch(label, value, onChange));

    public WristSwitch Switch(string label, string key, bool def, Action<bool>? onChange = null)
    {
        Config settings = WristMenu.SettingsOf(mod, file);
        WristSwitch made = Switch(label, settings.GetBool(key, def), on => { settings.Set(key, on); onChange?.Invoke(on); });
        settings.Watch(key, () => { made.Value = settings.GetBool(key, def); return true; });
        return made;
    }

    // A number with - and + beside it. step: how much one press changes; without it, a tenth of the way from min to max.
    // format: how the player reads it, such as v => $"{v * 100:0} %".
    public WristNumber Number(string label, float min, float max, float value, Action<float>? onChange = null, float step = 0, Func<float, string>? format = null) =>
        Add(new WristNumber(label, min, max, value, onChange, step, format));

    public WristNumber Number(string label, float min, float max, string key, float def, Action<float>? onChange = null, float step = 0, Func<float, string>? format = null)
    {
        Config settings = WristMenu.SettingsOf(mod, file);
        WristNumber made = Number(label, min, max, settings.GetFloat(key, def), v => { settings.Set(key, v); onChange?.Invoke(v); }, step, format);
        settings.Watch(key, () => { made.Value = settings.GetFloat(key, def); return true; });
        return made;
    }

    // One of a few, with < and > beside it. onChange gets its place in options, from 0.
    public WristChoice Choice(string label, string[] options, int index, Action<int>? onChange = null) => Add(new WristChoice(label, options, index, onChange));

    // The file has the option's text, so def is one of options.
    public WristChoice Choice(string label, string[] options, string key, string def, Action<int>? onChange = null)
    {
        Config settings = WristMenu.SettingsOf(mod, file);
        int Now() => Array.IndexOf(options, settings.Get(key, def)) is >= 0 and var at ? at : Math.Max(0, Array.IndexOf(options, def));
        WristChoice made = Choice(label, options, Now(), i => { settings.Set(key, options[i]); onChange?.Invoke(i); });
        settings.Watch(key, () => { made.Index = Now(); return true; });
        return made;
    }

    T Add<T>(T item) where T : WristItem
    {
        item.Mod = mod;
        lock (adding) Items = [.. Items, item];
        WristMenu.Changed();
        return item;
    }

    // --- in the menu -----------------------------------------------------------------------------------

    internal void TakeOut()
    {
        Placed?.Dispose();
        Rows?.Dispose();
        Placed = Rows = null;
        foreach (WristItem item in Items) item.TakeOut();
    }

    internal void Look(int frame)
    {
        if (!Ui.IsAlive(Placed) || !new UnityEngine.Component(Placed!.Target).gameObject!.activeInHierarchy) return;
        foreach (WristItem item in Items)
        {
            item.AskShown();
            if (frame % 36 == 3) item.AskText();
        }
    }

    // This page, or the list of all mods again.
    internal void Show(bool on)
    {
        if (!Ui.IsAlive(Placed)) return;
        UnityEngine.Transform own = new UnityEngine.Component(Placed!.Target).transform!;
        own.parent!.Find("H3Lib Scroll")!.gameObject!.SetActive(!on);
        own.gameObject!.SetActive(on);
        if (!on) return;
        foreach (WristItem item in Items)
        {
            item.AskShown();
            item.AskText();
        }
    }
}

public static partial class WristMenu
{
    const string SettingsSection = "H3Lib Settings";

    static void PlacePage(WristPage page, UnityEngine.Transform mods, UnityEngine.GameObject open, ReactiveButton model, UnityEngine.GameObject workshop)
    {
        var list = new UnityEngine.RectTransform(mods.Find("H3Lib Scroll")!);
        Rect view = list.rect;
        Vector3 middle = list.localPosition;
        (float letters, float height, float gap) = Measure(model, view.height);
        if (!Ui.IsAlive(page.Placed))
        {
            page.TakeOut();
            UnityEngine.GameObject whole = Ui.NewObject(page.Name, mods);
            whole.SetActive(false);
            UnityEngine.GameObject top = Ui.NewObject("Top", whole.transform!);
            var bar = new UnityEngine.RectTransform(top.transform!);
            bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(0.5f, 0.5f);
            bar.sizeDelta = new Vector2(view.width, height);
            bar.localPosition = new Vector3(middle.x, middle.y + (view.height - height) / 2, 0);
            var parts = new Parts(model, workshop, top.transform!, letters, height, gap, view.width);
            float back = view.width * 0.24f;
            ReactiveButton button = parts.Button(top.transform!, 0, back);
            SetText(button.GetComponentInChildren<TMP_Text>(true)!, "Back");
            button.OnClick!.AddListener(GameDelegate.UnityAction(button, () => page.Show(false)));
            TMP_Text title = parts.Text(top.transform!, back + gap * 2, view.width - back - gap * 2, letters * 1.25f);
            SetText(title, page.Title);

            float high = view.height - height - gap;
            var area = new Rect(middle.x - view.width / 2, middle.y - view.height / 2, view.width, high);
            UnityEngine.Transform rows = MakeScroll(whole.transform!, open, area, view.width, high, gap);
            page.Rows = GcHandle.Weak(rows.gameObject!.GetComponent<GameUI.VerticalLayoutGroup>()!);
            page.Placed = GcHandle.Weak(whole.AddComponent<GameUI.LayoutElement>());
        }
        var made = new Parts(model, workshop, new UnityEngine.Component(page.Rows!.Target).transform!, letters, height, gap, view.width);
        foreach (WristItem item in page.Items)
            if (!Ui.IsAlive(item.Placed)) item.Make(made);
    }

    // What the rows of a page are made of.
    internal sealed class Parts(ReactiveButton model, UnityEngine.GameObject workshop, UnityEngine.Transform rows, float letters, float height, float gap, float width)
    {
        public float Letters => letters;
        public float Height => height;
        public float Gap => gap;
        public float Width => width;

        public GameUI.LayoutElement Row(string name)
        {
            UnityEngine.GameObject go = Ui.NewObject(name, rows);
            Ui.SetSize(go, width, height);
            return go.GetComponent<GameUI.LayoutElement>()!;
        }

        public ReactiveButton Button(UnityEngine.Transform row, float left, float wide)
        {
            ReactiveButton made = CopyButton(model, workshop);
            Put(made.transform!, row, left, wide);
            foreach (TMP_Text text in Below<TMP_Text>(made.gameObject!)) text.alignment = TextAlignmentOptions.Center;
            return made;
        }

        public TMP_Text Text(UnityEngine.Transform row, float left, float wide, float size)
        {
            TMP_Text made = CopyText(model, workshop.transform!, "Text", size);
            Put(made.transform!, row, left, wide);
            return made;
        }

        // As wide as the page and as high as its words need.
        public TMP_Text Words(float size)
        {
            TMP_Text made = CopyText(model, workshop.transform!, "Text", size);
            made.textWrappingMode = TextWrappingModes.Normal;
            var room = made.gameObject!.AddComponent<GameUI.LayoutElement>();
            room.preferredWidth = width;
            made.transform!.SetParent(rows, false);
            return made;
        }

        static void Put(UnityEngine.Transform t, UnityEngine.Transform row, float left, float wide)
        {
            t.SetParent(row, false);
            var rect = new UnityEngine.RectTransform(t);
            rect.anchorMin = new Vector2(0, 0);
            rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(0, 0.5f);
            rect.anchoredPosition = new Vector2(left, 0);
            rect.sizeDelta = new Vector2(wide, 0);
        }
    }
}

// A line of text or a heading on a page. Label is its text.
public sealed class WristText : WristItem
{
    readonly bool _heading;
    Func<string>? _live;

    internal WristText(string text, Func<string>? live, bool heading) : base(text)
    {
        _live = live;
        _heading = heading;
    }

    private protected override string Text => _heading ? $"<b>{Label}</b>" : Label;
    private protected override void Press() { }

    internal override void Make(WristMenu.Parts parts)
    {
        TakeOut();
        Placed = GcHandle.Weak(parts.Words(_heading ? parts.Letters * 1.1f : parts.Letters * 0.9f));
    }

    internal override void AskText()
    {
        if (_live != null) Label = Ask(ref _live, "") ?? "";
    }

    internal override void Refresh()
    {
        if (!Ui.IsAlive(Placed)) return;
        var text = new TMP_Text(Placed!.Target);
        text.text = Text;
        text.alpha = Enabled ? 1 : 0.35f;
        ShowOrHide(text.gameObject!);
    }
}

// A value with a button on each side. Change it from any thread.
public abstract class WristStepper : WristItem
{
    readonly string _less, _more;
    GcHandle? _text, _minus, _plus;

    private protected WristStepper(string label, string less, string more) : base(label) => (_less, _more) = (less, more);

    private protected abstract void Step(int by);
    internal void StepForTest(int by) => Step(by);
    private protected override void Press() => Step(1);

    internal override void Make(WristMenu.Parts parts)
    {
        TakeOut();
        GameUI.LayoutElement row = parts.Row(Label);
        float each = parts.Height * 1.5f, words = parts.Width - (each + parts.Gap) * 2;
        _text = GcHandle.Weak(parts.Text(row.transform!, 0, words, parts.Letters));
        _minus = Side(-1, _less, words + parts.Gap);
        _plus = Side(1, _more, words + parts.Gap * 2 + each);
        Placed = GcHandle.Weak(row);

        GcHandle Side(int by, string sign, float left)
        {
            ReactiveButton button = parts.Button(row.transform!, left, each);
            WristMenu.SetText(button.GetComponentInChildren<TMP_Text>(true)!, sign);
            button.OnClick!.AddListener(GameDelegate.UnityAction(button, () => { if (Enabled) Step(by); }));
            return GcHandle.Weak(button);
        }
    }

    internal override void TakeOut()
    {
        base.TakeOut();
        _text?.Dispose();
        _minus?.Dispose();
        _plus?.Dispose();
        _text = _minus = _plus = null;
    }

    // The buttons, for a test.
    internal (ReactiveButton Less, ReactiveButton More)? Sides => Ui.IsAlive(_minus) && Ui.IsAlive(_plus) ? (new(_minus!.Target), new(_plus!.Target)) : null;

    internal override void Refresh()
    {
        if (!Ui.IsAlive(Placed)) return;
        var text = new TMP_Text(_text!.Target);
        WristMenu.SetText(text, Text);
        text.alpha = Enabled ? 1 : 0.35f;
        Fade(new ReactiveButton(_minus!.Target));
        Fade(new ReactiveButton(_plus!.Target));
        ShowOrHide(new UnityEngine.Component(Placed!.Target).gameObject!);
    }
}

public sealed class WristNumber : WristStepper
{
    readonly Action<float>? _onChange;
    readonly Func<float, string> _format;
    float _value;

    internal WristNumber(string label, float min, float max, float value, Action<float>? onChange, float step, Func<float, string>? format) : base(label, "-", "+")
    {
        if (!(max > min)) throw new ArgumentException($"'{label}': max {max} must be more than min {min}");
        (Min, Max, StepSize) = (min, max, step > 0 ? step : (max - min) / 10);
        _value = Math.Clamp(value, min, max);
        _onChange = onChange;
        _format = format ?? (v => v.ToString("0.##", CultureInfo.InvariantCulture));
    }

    public float Min { get; }
    public float Max { get; }
    public float StepSize { get; }

    // Setting it from code does not run onChange.
    public float Value { get => _value; set => Set(ref _value, Math.Clamp(value, Min, Max)); }

    private protected override string Text => $"{Label}: {_format(Value)}";

    private protected override void Step(int by)
    {
        // To the next whole step, also from a value in between.
        double steps = Math.Round((Value - Min) / StepSize, 3);
        double next = by > 0 ? Math.Floor(steps) + 1 : Math.Ceiling(steps) - 1;
        float value = Math.Clamp((float)Math.Round(Min + next * StepSize, 5), Min, Max);
        if (value == Value) return;
        Value = value;
        _onChange?.Invoke(value);
    }
}

public sealed class WristChoice : WristStepper
{
    readonly Action<int>? _onChange;
    readonly string[] _options;
    int _index;

    internal WristChoice(string label, string[] options, int index, Action<int>? onChange) : base(label, "<", ">")
    {
        if (options.Length == 0) throw new ArgumentException($"'{label}' has nothing to choose from");
        _options = options;
        _index = Math.Clamp(index, 0, options.Length - 1);
        _onChange = onChange;
    }

    // Setting it from code does not run onChange.
    public int Index { get => _index; set => Set(ref _index, Math.Clamp(value, 0, _options.Length - 1)); }
    public string Value => _options[Index];

    private protected override string Text => $"{Label}: <color=#7CFC7C>{Value}</color>";

    // After the last comes the first.
    private protected override void Step(int by)
    {
        Index = (Index + by + _options.Length) % _options.Length;
        _onChange?.Invoke(Index);
    }
}
