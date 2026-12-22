using System;
using System.Collections.Generic;
using System.Globalization;
using H3Game.Footlong.VendOS.UI;
using H3Game.TMPro;
using H3Lib.Unity;
using ConfiguR = H3Game.Footlong.VendOS.ConfiguR.ConfiguR;
using GameUI = H3Game.UnityEngine.UI;
using UnityEngine = H3Game.UnityEngine;

namespace H3Lib;

// Anything on a page. The game destroys it with its vendo (Alive turns false); changing it after that
// does nothing.
public abstract class VendoItem
{
    readonly GcHandle _component;

    internal VendoItem(UnityEngine.Component component) => _component = GcHandle.Weak(component);

    public bool Alive => Ui.IsAlive(_component);

    // Hidden items take no room.
    public bool Visible
    {
        get => Alive && new UnityEngine.Component(Ptr).gameObject!.activeSelf;
        set { if (Alive) new UnityEngine.Component(Ptr).gameObject!.SetActive(value); }
    }

    // The game's component, for anything not covered here.
    protected nint Ptr => _component.Target;
}

// A container that arranges what you add to it: a page (top to bottom), a row or a grid.
public class VendoGroup : VendoItem
{
    private protected readonly VendoApp App;
    private protected readonly ConfiguR Templates;

    internal VendoGroup(VendoApp app, GameUI.LayoutGroup layout, ConfiguR templates) : base(layout)
    {
        App = app;
        Templates = templates;
    }

    // --- text ------------------------------------------------------------------------------------

    // A large heading.
    public VendoText Title(string text) => Text(text, 18);

    // Text (TextMeshPro rich text). Wraps at the edge of the page and takes the height it needs.
    public VendoText Text(string text, float size = 10)
    {
        var template = new TMP_Text(Templates._tabButton!.GetComponentInChildren(TMP_Text.GameClass.TypeObject, true)!);
        var tmp = new TMP_Text(Copy(template, "Text"));
        tmp.enableAutoSizing = false;
        tmp.fontSize = size;
        tmp.color = new Color(1, 1, 1);
        tmp.alignment = TextAlignmentOptions.TopLeft;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.raycastTarget = false;
        // On a page it gets the whole width, so alignment and <pos> tags work; in a row, what it needs.
        if (this is VendoPage)
            new GameUI.LayoutElement(tmp.gameObject!.AddComponent(GameUI.LayoutElement.GameClass.TypeObject)!).flexibleWidth = 1;
        return new VendoText(tmp) { Text = text };
    }

    // --- controls --------------------------------------------------------------------------------

    public VendoButton Button(string label, Action onClick, float width = 140, float height = 24)
    {
        var button = new GameUI.Button(Copy(Templates._tabButton!, "Button " + label));
        Ui.SetSize(button.gameObject!, width, height);
        button.onClick!.AddListener(GameDelegate.UnityAction(button, onClick));
        return new VendoButton(button) { Label = label };
    }

    // An on/off switch, like ConfiguR's. onChange runs when the player changes it.
    public VendoToggle Toggle(string label, bool value, Action<bool> onChange) =>
        new(new VendOSToggle(CopyCell(Templates._vendOSToggle!, "Toggle " + label)), label, value, onChange);

    // One that keeps its value in the app's Settings under key. def is used until there is one.
    public VendoToggle Toggle(string label, string key, bool def, Action<bool>? onChange = null)
    {
        Config settings = App.Settings;
        VendoToggle toggle = Toggle(label, settings.GetBool(key, def), on => { settings.Set(key, on); onChange?.Invoke(on); });
        settings.Watch(key, () => { toggle.Value = settings.GetBool(key, def); return toggle.Alive; });
        return toggle;
    }

    // A slider from min to max; whole: only whole numbers.
    public VendoSlider Slider(string label, float min, float max, float value, Action<float> onChange, bool whole = false) =>
        new(new FreeVendOSSlider(CopyCell(Templates._freeVendOSSlider!, "Slider " + label)), label, min, max, value, onChange, whole);

    public VendoSlider Slider(string label, float min, float max, string key, float def, Action<float>? onChange = null, bool whole = false)
    {
        Config settings = App.Settings;
        VendoSlider slider = Slider(label, min, max, settings.GetFloat(key, def), v => { settings.Set(key, v); onChange?.Invoke(v); }, whole);
        settings.Watch(key, () => { slider.Value = settings.GetFloat(key, def); return slider.Alive; });
        return slider;
    }

    // One of a few options, by index: a slider that stops at each. Keep the names short.
    public VendoChoice Choice(string label, string[] options, int index, Action<int> onChange) =>
        new(new FixedVendOSSlider(CopyCell(Templates._fixedVendOSSlider!, "Choice " + label)), label, options, index, onChange);

    // Settings keep the option's name, so options can be added and moved later.
    public VendoChoice Choice(string label, string[] options, string key, string def, Action<int>? onChange = null)
    {
        Config settings = App.Settings;
        int Saved()
        {
            int i = Array.IndexOf(options, settings.Get(key, def));
            return i >= 0 ? i : Math.Max(0, Array.IndexOf(options, def));
        }
        VendoChoice choice = Choice(label, options, Saved(), i => { settings.Set(key, options[i]); onChange?.Invoke(i); });
        settings.Watch(key, () => { choice.Index = Saved(); return choice.Alive; });
        return choice;
    }

    // A text the player can change with a keyboard: a button with the text, and the label next to it.
    public VendoInput Input(string label, string text, Action<string> onChange, int maxLength = 100)
    {
        VendoGroup row = Row();
        VendoInput input = null!;
        VendoButton button = row.Button("", () => App.AskText(label, input.Text, typed =>
        {
            if (typed == input.Text) return;
            input.Text = typed;
            onChange(typed);
        }, maxLength));
        row.Text(label);
        return input = new VendoInput(new UnityEngine.Component(row.Ptr), button) { Text = text };
    }

    public VendoInput Input(string label, string key, string def, Action<string>? onChange = null, int maxLength = 100)
    {
        Config settings = App.Settings;
        VendoInput input = Input(label, settings.Get(key, def), typed => { settings.Set(key, typed); onChange?.Invoke(typed); }, maxLength);
        settings.Watch(key, () => { input.Text = settings.Get(key, def); return input.Alive; });
        return input;
    }

    // --- pictures and layout ---------------------------------------------------------------------

    // A picture (see VendoIcon for making sprites), fitted inside width x height.
    public VendoImage Image(UnityEngine.Sprite? sprite, float width, float height)
    {
        GameUI.Image image = Ui.NewImage("Image", Parent, new Color(1, 1, 1));
        image.sprite = sprite;
        image.preserveAspect = true;
        image.raycastTarget = false;
        Ui.SetSize(image.gameObject!, width, height);
        return new VendoImage(image);
    }

    public void Space(float height) => Ui.SetSize(Ui.NewObject("Space", Parent), 1, height);

    // Items side by side on a panel of that colour, as wide as the page.
    public VendoGroup Card(Color color, int padding = 8)
    {
        VendoGroup row = Row();
        var component = new UnityEngine.Component(row.Ptr);
        var back = new GameUI.Image(component.gameObject!.AddComponent(GameUI.Image.GameClass.TypeObject)!);
        back.color = color;
        new GameUI.LayoutElement(component.gameObject!.AddComponent(GameUI.LayoutElement.GameClass.TypeObject)!).flexibleWidth = 1;
        UnityEngine.RectOffset around = new GameUI.HorizontalLayoutGroup(row.Ptr).padding!;
        around.left = around.right = around.top = around.bottom = padding;
        return row;
    }

    // Behind everything on it: a page, or the panel of a Card. Other rows and grids have none.
    public Color Background
    {
        set { if (Panel() is { } panel) panel.color = value; }
    }

    private protected virtual GameUI.Image? Panel() =>
        Alive ? GameUI.Image.From(new UnityEngine.Component(Ptr).GetComponent(GameUI.Image.GameClass.TypeObject)) : null;

    // Items side by side.
    public VendoGroup Row()
    {
        UnityEngine.GameObject go = Ui.NewObject("Row", Parent);
        var layout = new GameUI.HorizontalLayoutGroup(go.AddComponent(GameUI.HorizontalLayoutGroup.GameClass.TypeObject)!);
        Ui.Arrange(layout);
        layout.childAlignment = UnityEngine.TextAnchor.MiddleLeft;
        return new VendoGroup(App, layout, Templates);
    }

    // Items of one size, as many to a line as fit. The default is the size of toggles and sliders.
    public VendoGroup Grid(float width = 120, float height = 40)
    {
        UnityEngine.GameObject go = Ui.NewObject("Grid", Parent);
        var layout = new GameUI.GridLayoutGroup(go.AddComponent(GameUI.GridLayoutGroup.GameClass.TypeObject)!);
        layout.cellSize = new Vector2(width, height);
        layout.spacing = new Vector2(4, 4);
        // Without this a grid is only as wide as a square arrangement needs.
        new GameUI.LayoutElement(go.AddComponent(GameUI.LayoutElement.GameClass.TypeObject)!).flexibleWidth = 1;
        return new VendoGroup(App, layout, Templates);
    }

    UnityEngine.Transform Parent => Alive
        ? new UnityEngine.Component(Ptr).transform!
        : throw new InvalidOperationException("adding to a page whose vendo is gone");

    // ConfiguR's controls are made for the cells of a grid; on a page or row they need a size.
    nint CopyCell(UnityEngine.Component template, string name)
    {
        nint copy = Copy(template, name);
        Ui.SetSize(new UnityEngine.Component(copy).gameObject!, 120, 40);
        return copy;
    }

    nint Copy(UnityEngine.Component template, string name)
    {
        UnityEngine.Object copy = UnityEngine.Object.Instantiate(template, Parent, false)
            ?? throw new InvalidOperationException($"copying {template.name} gave nothing");
        copy.name = name;
        return copy;
    }
}

// A page of a VendoApp: 512 x 230 units, filled from the top down. Scrolls when it is too full.
public sealed class VendoPage : VendoGroup
{
    public const float Width = 512, Height = 230.4f;
    const int Margin = 12, ScrollbarWidth = 8;

    readonly GcHandle _scroll;

    internal VendoPage(VendoApp app, UnityEngine.Transform root, ConfiguR templates) : this(app, NewScroll(root, templates), templates) { }

    VendoPage(VendoApp app, GameUI.ScrollRect scroll, ConfiguR templates) : base(app, NewContent(scroll), templates) =>
        _scroll = GcHandle.Weak(scroll);

    // Runs each time the player gets to this page, by any button, the vendo's Back and Forward included.
    // The place to refresh what it shows.
    public event Action? Shown;

    internal void OnShown()
    {
        try
        {
            Shown?.Invoke();
        }
        catch (Exception e)
        {
            Log.Error("in a page's Shown", e);
        }
    }

    private protected override GameUI.Image? Panel() =>
        Ui.IsAlive(_scroll) ? GameUI.Image.From(new UnityEngine.Component(_scroll.Target).GetComponent(GameUI.Image.GameClass.TypeObject)) : null;

    // How far down it is scrolled: 0 top, 1 bottom.
    public float Scroll
    {
        get => Ui.IsAlive(_scroll) ? 1 - new GameUI.ScrollRect(_scroll.Target).verticalNormalizedPosition : 0;
        set { if (Ui.IsAlive(_scroll)) new GameUI.ScrollRect(_scroll.Target).verticalNormalizedPosition = 1 - Math.Clamp(value, 0, 1); }
    }

    public new bool Visible
    {
        get => Ui.IsAlive(_scroll) && new GameUI.ScrollRect(_scroll.Target).gameObject!.activeSelf;
        set { if (Ui.IsAlive(_scroll)) new GameUI.ScrollRect(_scroll.Target).gameObject!.SetActive(value); }
    }

    static GameUI.ScrollRect NewScroll(UnityEngine.Transform root, ConfiguR templates)
    {
        // Invisible, but it catches drags that start between items.
        GameUI.Image back = Ui.NewImage("Page", root, new Color(0, 0, 0, 0));
        UnityEngine.GameObject go = back.gameObject!;
        var scroll = new GameUI.ScrollRect(go.AddComponent(GameUI.ScrollRect.GameClass.TypeObject)!);
        UnityEngine.GameObject viewport = Ui.NewObject("Viewport", go.transform!);
        viewport.AddComponent(GameUI.RectMask2D.GameClass.TypeObject);
        scroll.viewport = new UnityEngine.RectTransform(viewport.transform!);
        scroll.horizontal = false;
        scroll.movementType = GameUI.ScrollRect_MovementType.Clamped;

        nint model = templates.GetComponentInChildren(GameUI.ScrollRect.GameClass.TypeObject, true);
        GameUI.Scrollbar? bar = GameUI.ScrollRect.From(model)?.verticalScrollbar;
        if (bar == null) return scroll;
        scroll.scrollSensitivity = new GameUI.ScrollRect(model).scrollSensitivity;
        var copy = new GameUI.Scrollbar(UnityEngine.Object.Instantiate(bar, go.transform!, false)!);
        var rect = new UnityEngine.RectTransform(copy.transform!);
        rect.anchorMin = new Vector2(1, 0);
        rect.anchorMax = rect.pivot = new Vector2(1, 1);
        rect.anchoredPosition = new Vector2(0, 0);
        rect.sizeDelta = new Vector2(ScrollbarWidth, 0);
        copy.gameObject!.SetActive(true);
        scroll.verticalScrollbar = copy;
        scroll.verticalScrollbarVisibility = GameUI.ScrollRect_ScrollbarVisibility.AutoHide;
        return scroll;
    }

    static GameUI.LayoutGroup NewContent(GameUI.ScrollRect scroll)
    {
        UnityEngine.GameObject go = Ui.NewObject("Content", scroll.viewport!);
        var rect = new UnityEngine.RectTransform(go.transform!);
        rect.anchorMin = new Vector2(0, 1);
        rect.anchorMax = rect.pivot = new Vector2(1, 1);
        rect.anchoredPosition = rect.sizeDelta = new Vector2(0, 0);
        var layout = new GameUI.VerticalLayoutGroup(go.AddComponent(GameUI.VerticalLayoutGroup.GameClass.TypeObject)!);
        Ui.Arrange(layout);
        UnityEngine.RectOffset padding = layout.padding!;
        padding.left = padding.top = padding.bottom = Margin;
        padding.right = Margin + ScrollbarWidth;
        var fitter = new GameUI.ContentSizeFitter(go.AddComponent(GameUI.ContentSizeFitter.GameClass.TypeObject)!);
        fitter.verticalFit = GameUI.ContentSizeFitter_FitMode.PreferredSize;
        scroll.content = rect;
        return layout;
    }
}

public sealed class VendoText : VendoItem
{
    internal VendoText(TMP_Text text) : base(text) { }

    public TMP_Text Component => new(Ptr);
    public string Text { get => Alive ? Component.text ?? "" : ""; set { if (Alive) Component.text = value; } }
    public Color Color { set { if (Alive) Component.color = value; } }

    // For text from elsewhere, such as a file: keeps TextMeshPro from reading it as rich-text tags.
    public static string Plain(string s) => s.Replace("<", "<noparse><</noparse>");
}

public sealed class VendoInput : VendoItem
{
    const int MostShown = 22;
    string _text = "";

    internal VendoInput(UnityEngine.Component row, VendoButton button) : base(row) => Button = button;

    public VendoButton Button { get; }

    // Setting it from code does not run onChange.
    public string Text
    {
        get => _text;
        set
        {
            _text = value;
            Button.Label = value.Length == 0 ? "<color=#AAAAAA>empty</color>"
                : VendoText.Plain(value.Length > MostShown ? value[..(MostShown - 3)] + "..." : value);
        }
    }
}

public sealed class VendoButton : VendoItem
{
    internal VendoButton(GameUI.Button button) : base(button) { }

    public GameUI.Button Component => new(Ptr);

    public string Label
    {
        get => Alive ? Find()?.text ?? "" : "";
        set { if (Alive && Find() is { } label) label.text = value; }
    }

    // The size of the label's letters.
    public float TextSize
    {
        set
        {
            if (!Alive || Find() is not { } label) return;
            label.enableAutoSizing = false;
            label.fontSize = value;
        }
    }

    // The button itself. The game's own picture is tinted with it, and still lights up when pointed at.
    public Color Color
    {
        set { if (Alive && Component.image is { } image) image.color = value; }
    }

    // A disabled button is greyed out and can't be pressed.
    public bool Enabled { get => Alive && Component.interactable; set { if (Alive) Component.interactable = value; } }

    TMP_Text? Find() => TMP_Text.From(Component.GetComponentInChildren(TMP_Text.GameClass.TypeObject, true));
}

public sealed class VendoToggle : VendoItem
{
    bool _value;

    internal VendoToggle(VendOSToggle toggle, string label, bool value, Action<bool> onChange) : base(toggle)
    {
        _value = value;
        Il2CppField getter = VendOSToggle.GameClass.Field("_getValue"), changed = VendOSToggle.GameClass.Field("OnChange");
        toggle.SetValues(label, "Off", "On", GameDelegate.FloatFunc(getter.Class, toggle, () => _value ? 1 : 0));
        GameDelegate.Listen<bool>(changed.GetObject(toggle), toggle, on =>
        {
            if (on == _value) return;   // our own refresh
            _value = on;
            onChange(on);
        });
    }

    public VendOSToggle Component => new(Ptr);

    // Setting it from code does not run onChange.
    public bool Value
    {
        get => _value;
        set
        {
            if (value == _value) return;
            _value = value;
            if (Alive) Component.RefreshValue();
        }
    }
}

public sealed class VendoSlider : VendoItem
{
    readonly string _label;
    float _value;

    internal VendoSlider(FreeVendOSSlider slider, string label, float min, float max, float value, Action<float> onChange, bool whole) : base(slider)
    {
        _label = label;
        _value = Math.Clamp(value, min, max);
        slider.RoundToInt = whole;
        slider.Slider!.wholeNumbers = whole;
        Il2CppField getter = FreeVendOSSlider.GameClass.Field("_getValue"), changed = FreeVendOSSlider.GameClass.Field("OnChange");
        slider.SetOptions(label, min, max, GameDelegate.FloatFunc(getter.Class, slider, () => _value));
        GameDelegate.Listen<float>(changed.GetObject(slider), slider, v =>
        {
            if (v == _value) return;
            _value = v;
            ShowValue();
            onChange(v);
        });
        // The game's own number is tiny, only shows whole numbers and starts out wrong.
        slider._valueText!.enabled = false;
        ShowValue();
    }

    void ShowValue() => Component.Label!.text = $"{_label}: {_value.ToString("0.##", CultureInfo.InvariantCulture)}";

    public FreeVendOSSlider Component => new(Ptr);

    // Setting it from code does not run onChange.
    public float Value
    {
        get => _value;
        set
        {
            if (value == _value) return;
            _value = value;
            if (!Alive) return;
            Component.RefreshValue();
            ShowValue();
        }
    }
}

public sealed class VendoChoice : VendoItem
{
    int _index;

    internal VendoChoice(FixedVendOSSlider slider, string label, string[] options, int index, Action<int> onChange) : base(slider)
    {
        if (options.Length < 2) throw new ArgumentException($"choice {label} needs at least two options");
        Options = options;
        _index = Math.Clamp(index, 0, options.Length - 1);
        Il2CppField getter = FixedVendOSSlider.GameClass.Field("_getValue"), changed = FixedVendOSSlider.GameClass.Field("OnChange");
        slider.SetOptions(label, GameArray.Strings(options), GameDelegate.FloatFunc(getter.Class, slider, () => _index));
        GameDelegate.Listen<int>(changed.GetObject(slider), slider, i =>
        {
            if (i == _index) return;
            _index = i;
            onChange(i);
        });

        // The game runs the handle from the middle of the first name to the middle of the last, but works
        // that out from where the names are, and they aren't laid out yet. Equal widths make it simple.
        UnityEngine.Transform names = slider._optionsContainer!;
        for (int i = 0; i < names.childCount; i++)
        {
            var size = new GameUI.LayoutElement(names.GetChild(i)!.gameObject!.AddComponent(GameUI.LayoutElement.GameClass.TypeObject)!);
            size.minWidth = size.preferredWidth = 0;
            size.flexibleWidth = 1;
        }
        var row = new GameUI.HorizontalLayoutGroup(names.GetComponent(GameUI.HorizontalLayoutGroup.GameClass.TypeObject)!);
        row.childControlWidth = row.childForceExpandWidth = true;
        row.spacing = 0;
        UnityEngine.RectOffset padding = row.padding!;
        padding.left = padding.right = 0;
        UnityEngine.RectTransform track = slider._handleSlideArea!;
        float half = 0.5f / options.Length;
        track.anchorMin = new Vector2(half, 0);
        track.anchorMax = new Vector2(1 - half, 1);
        track.offsetMin = track.offsetMax = new Vector2(0, 0);
    }

    public FixedVendOSSlider Component => new(Ptr);
    public IReadOnlyList<string> Options { get; }

    // Setting it from code does not run onChange.
    public int Index
    {
        get => _index;
        set
        {
            if (value == _index) return;
            _index = value;
            if (Alive) Component.RefreshValue();
        }
    }
}

public sealed class VendoImage : VendoItem
{
    internal VendoImage(GameUI.Image image) : base(image) { }

    public GameUI.Image Component => new(Ptr);
    public UnityEngine.Sprite? Sprite { set { if (Alive) Component.sprite = value; } }
}
