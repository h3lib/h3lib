using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using H3Game.TMPro;
using H3Lib.Unity;
using App = H3Game.Footlong.VendOS.App;
using ConfiguR = H3Game.Footlong.VendOS.ConfiguR.ConfiguR;
using FivR = H3Game.Footlong.VendOS.FivR.FivR;
using VendOS = H3Game.Footlong.VendOS.VendOS;
using UnityEngine = H3Game.UnityEngine;

namespace H3Lib;

// A vendo app of your own:
//
//   sealed class MyApp : VendoApp
//   {
//       public MyApp() : base("MYAPP", new Color(0.2f, 0.6f, 0.3f)) { }
//       protected override void Build(VendoPage page)
//       {
//           page.Title("My app");
//           page.Button("Press me", () => Log.Info("pressed"));
//       }
//   }
//
//   protected override void OnLoad() => VendoApp.Register<MyApp>();
//
// Every vendo gets its own instance. The app is built from nothing: its own canvas, not a copy of
// another app. Only the button and text templates come from the game's ConfiguR app.
public abstract unsafe class VendoApp(string name, Color color)
{
    public string Name { get; } = name;
    public Color Color { get; } = color;

    // The vendo this instance is on, and the game's side of the app. Set before Build.
    public VendOS VendOS { get; private set; } = null!;
    public App App { get; private set; } = null!;

    // The launcher button's picture. Default: the name in block letters.
    protected virtual UnityEngine.Sprite? MakeIcon() => VendoIcon.FromText(Name);

    // Fill the page. Runs once per vendo, just before the vendo starts.
    protected abstract void Build(VendoPage page);

    // Shows this app on its vendo.
    public void Open() => VendOS.NavigateAppState(App, 0);

    // --- registering -----------------------------------------------------------------------------

    static readonly List<Func<VendoApp>> registered = new();
    static delegate* unmanaged<nint, nint, void> origStart;

    // Adds the app to every vendo that starts from now on. Call from OnLoad.
    public static void Register<T>() where T : VendoApp, new()
    {
        VendoApps.Init();
        registered.Add(() => new T());
        if (origStart == null)
            origStart = (delegate* unmanaged<nint, nint, void>)Hook.Install(VendOS.Methods.Start,
                (delegate* unmanaged<nint, nint, void>)&StartHook);
    }

    [UnmanagedCallersOnly]
    static void StartHook(nint self, nint method)
    {
        // Before the original: VendOS collects its apps while it starts.
        foreach (Func<VendoApp> make in registered)
        {
            try
            {
                make().AddTo(new VendOS(self));
            }
            catch (Exception e)
            {
                Log.Error("adding a vendo app", e);
            }
        }
        origStart(self, method);
    }

    // --- building --------------------------------------------------------------------------------

    void AddTo(VendOS vendos)
    {
        UnityEngine.Transform? container = VendoApps.Container(vendos);
        if (container == null || VendoApps.Find(container, Name) != null) return;
        FivR model = FivR.From(container.GetComponentInChildren(FivR.GameClass.TypeObject, true))
            ?? throw new InvalidOperationException("no FivR app to take the canvas settings from");
        VendOS = vendos;

        // Built switched off, so that nothing runs until it is complete.
        UnityEngine.GameObject go = Ui.NewObject(Name, container);
        go.SetActive(false);
        try
        {
            AddCanvas(go, model);
            App = new App(go.AddComponent(App.GameClass.TypeObject)!);
            VendoApps.SetNameColor(App, Name, Color);
            // Lists the game expects to exist. FivR's own are empty and only read.
            App._raycasters = model._raycasters;
            App._unlockedGameModeDefinitions = model._unlockedGameModeDefinitions;
            App._unlockedSceneDefinitions = model._unlockedSceneDefinitions;
            App._appIcon = MakeIcon();

            UnityEngine.UI.Image background = Ui.NewImage("Background", go.transform!, new Color(0.09f, 0.10f, 0.12f));
            Ui.Fill(background.transform!);
            Build(new VendoPage(this, go.transform!, Templates(container)));
        }
        catch
        {
            // Never leave half an app for VendOS to find.
            go.transform!.SetParent(null, false);
            UnityEngine.Object.Destroy(go);
            throw;
        }
        go.SetActive(model.gameObject!.activeSelf);
        MakeShootable(vendos, go);
        Log.Info($"app {Name} added to VendOS 0x{vendos.Ptr:x}");
    }

    static ConfiguR Templates(UnityEngine.Transform container) =>
        ConfiguR.From(container.GetComponentInChildren(ConfiguR.GameClass.TypeObject, true))
        ?? throw new InvalidOperationException("no ConfiguR app to take the button from");

    // Shooting the screen clicks it, but only on canvases in the handler's list, which it reads in its
    // Start (after VendOS's, normally).
    static void MakeShootable(VendOS vendos, UnityEngine.GameObject go)
    {
        H3Game.Footlong.SharedUI.GetHitToUISpace? handler = vendos._shootUIHandler;
        nint old = handler == null ? 0 : handler._canvases;
        if (handler == null || old == 0) return;
        int n = (int)Il2Cpp.ArrayLength(old);
        nint grown = Il2Cpp.Api.array_new(UnityEngine.Canvas.GameClass.Ptr, (nuint)n + 1);
        new Span<nint>(Il2Cpp.ArrayData<nint>(old), n).CopyTo(new Span<nint>(Il2Cpp.ArrayData<nint>(grown), n));
        Il2Cpp.ArrayData<nint>(grown)[n] = go.GetComponent(UnityEngine.Canvas.GameClass.TypeObject);
        handler._canvases = grown;
    }

    // The canvas and the two raycasters (mouse-like pointers, VR hands) every app has, set up like FivR's.
    static void AddCanvas(UnityEngine.GameObject go, FivR model)
    {
        nint canvasType = UnityEngine.Canvas.GameClass.TypeObject;
        var from = new UnityEngine.Canvas(model.GetComponent(canvasType)!);
        var canvas = new UnityEngine.Canvas(go.AddComponent(canvasType)!);
        canvas.additionalShaderChannels = from.additionalShaderChannels;   // TextMeshPro needs these
        canvas.overrideSorting = from.overrideSorting;
        canvas.sortingOrder = from.sortingOrder;

        go.AddComponent(UnityEngine.UI.GraphicRaycaster.GameClass.TypeObject);

        Il2CppClass tracked = Il2CppClass.Find("UnityEngine.XR.Interaction.Toolkit.UI", "TrackedDeviceGraphicRaycaster");
        nint fromRay = model.GetComponent(tracked.TypeObject), ray = go.AddComponent(tracked.TypeObject);
        if (fromRay == 0 || ray == 0) return;
        foreach (string flag in (string[])["m_IgnoreReversedGraphics", "m_CheckFor2DOcclusion", "m_CheckFor3DOcclusion"])
            tracked.Field(flag).Set(ray, tracked.Field(flag).Get<bool>(fromRay));
        foreach (string number in (string[])["m_BlockingMask", "m_RaycastTriggerInteraction"])
            tracked.Field(number).Set(ray, tracked.Field(number).Get<int>(fromRay));
    }
}

// The page of a VendoApp: 512 x 230 units, filled from the top down.
public sealed class VendoPage
{
    public const float Width = 512, Height = 230.4f;
    const float Margin = 12, Gap = 6;

    readonly VendoApp _app;
    readonly UnityEngine.Transform _root;
    readonly ConfiguR _templates;
    float _y = Margin;

    internal VendoPage(VendoApp app, UnityEngine.Transform root, ConfiguR templates)
    {
        _app = app;
        _root = root;
        _templates = templates;
    }

    // A large heading.
    public VendoText Title(string text) => AddText(text, 18, 24);

    // A line of text (TextMeshPro rich text); lines > 1 leaves room for more.
    public VendoText Text(string text, int lines = 1) => AddText(text, 10, 13 * lines);

    public VendoButton Button(string label, Action onClick)
    {
        var button = new UnityEngine.UI.Button(Copy(_templates._tabButton!, "Button " + label));
        Place(button.transform!, 140, 24);
        button.onClick!.AddListener(GameDelegate.UnityAction(button, onClick));
        return new VendoButton(button) { Label = label };
    }

    VendoText AddText(string text, float size, float height)
    {
        var template = new TMP_Text(_templates._tabButton!.GetComponentInChildren(TMP_Text.GameClass.TypeObject, true)!);
        var tmp = new TMP_Text(Copy(template, "Text"));
        Place(tmp.transform!, Width - 2 * Margin, height);
        tmp.enableAutoSizing = false;
        tmp.fontSize = size;
        tmp.color = new Color(1, 1, 1);
        tmp.alignment = TextAlignmentOptions.TopLeft;
        tmp.raycastTarget = false;
        return new VendoText(tmp) { Text = text };
    }

    nint Copy(UnityEngine.Component template, string name)
    {
        UnityEngine.Object copy = UnityEngine.Object.Instantiate(template, _root, false)
            ?? throw new InvalidOperationException($"copying {template.name} gave nothing");
        copy.name = name;
        return copy;
    }

    void Place(UnityEngine.Transform t, float width, float height)
    {
        var rect = new UnityEngine.RectTransform(t);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(Margin, -_y);
        _y += height + Gap;
        if (_y > Height) Log.Warn($"app {_app.Name}: the page is full, '{t.name}' runs off the bottom");
    }
}

public sealed class VendoText(TMP_Text text)
{
    public TMP_Text Component { get; } = text;
    public string Text { get => Component.text; set => Component.text = value; }
}

public sealed class VendoButton(UnityEngine.UI.Button button)
{
    readonly TMP_Text? _label = TMP_Text.From(button.GetComponentInChildren(TMP_Text.GameClass.TypeObject, true));

    public UnityEngine.UI.Button Component { get; } = button;
    public string Label { get => _label?.text ?? ""; set { if (_label != null) _label.text = value; } }
}

// Making UI objects from nothing.
static class Ui
{
    public static UnityEngine.GameObject NewObject(string name, UnityEngine.Transform parent)
    {
        nint raw = UnityEngine.GameObject.GameClass.New();
        UnityEngine.GameObject.GameClass.Method(".ctor", "System.String").Invoke(raw, Il2Cpp.String(name));
        var go = new UnityEngine.GameObject(raw);
        go.layer = parent.gameObject!.layer;
        go.AddComponent(UnityEngine.RectTransform.GameClass.TypeObject);   // replaces the plain Transform
        go.transform!.SetParent(parent, false);
        Fill(go.transform);
        return go;
    }

    public static UnityEngine.UI.Image NewImage(string name, UnityEngine.Transform parent, Color color)
    {
        UnityEngine.GameObject go = NewObject(name, parent);
        var image = new UnityEngine.UI.Image(go.AddComponent(UnityEngine.UI.Image.GameClass.TypeObject)!);
        image.color = color;
        return image;
    }

    // Covers its whole parent.
    public static void Fill(UnityEngine.Transform t)
    {
        var rect = new UnityEngine.RectTransform(t);
        rect.anchorMin = rect.offsetMin = rect.offsetMax = new Vector2(0, 0);
        rect.anchorMax = new Vector2(1, 1);
    }
}

// Draws launcher icons: white 5x7 block letters on transparent.
public static class VendoIcon
{
    const int Width = 512, Height = 128;

    // Five columns per character, lowest bit at the top.
    static readonly Dictionary<char, byte[]> Font = new()
    {
        ['A'] = [0x7E, 0x11, 0x11, 0x11, 0x7E], ['B'] = [0x7F, 0x49, 0x49, 0x49, 0x36], ['C'] = [0x3E, 0x41, 0x41, 0x41, 0x22],
        ['D'] = [0x7F, 0x41, 0x41, 0x22, 0x1C], ['E'] = [0x7F, 0x49, 0x49, 0x49, 0x41], ['F'] = [0x7F, 0x09, 0x09, 0x09, 0x01],
        ['G'] = [0x3E, 0x41, 0x49, 0x49, 0x7A], ['H'] = [0x7F, 0x08, 0x08, 0x08, 0x7F], ['I'] = [0x00, 0x41, 0x7F, 0x41, 0x00],
        ['J'] = [0x20, 0x40, 0x41, 0x3F, 0x01], ['K'] = [0x7F, 0x08, 0x14, 0x22, 0x41], ['L'] = [0x7F, 0x40, 0x40, 0x40, 0x40],
        ['M'] = [0x7F, 0x02, 0x0C, 0x02, 0x7F], ['N'] = [0x7F, 0x04, 0x08, 0x10, 0x7F], ['O'] = [0x3E, 0x41, 0x41, 0x41, 0x3E],
        ['P'] = [0x7F, 0x09, 0x09, 0x09, 0x06], ['Q'] = [0x3E, 0x41, 0x51, 0x21, 0x5E], ['R'] = [0x7F, 0x09, 0x19, 0x29, 0x46],
        ['S'] = [0x46, 0x49, 0x49, 0x49, 0x31], ['T'] = [0x01, 0x01, 0x7F, 0x01, 0x01], ['U'] = [0x3F, 0x40, 0x40, 0x40, 0x3F],
        ['V'] = [0x1F, 0x20, 0x40, 0x20, 0x1F], ['W'] = [0x3F, 0x40, 0x38, 0x40, 0x3F], ['X'] = [0x63, 0x14, 0x08, 0x14, 0x63],
        ['Y'] = [0x07, 0x08, 0x70, 0x08, 0x07], ['Z'] = [0x61, 0x51, 0x49, 0x45, 0x43], ['0'] = [0x3E, 0x51, 0x49, 0x45, 0x3E],
        ['1'] = [0x00, 0x42, 0x7F, 0x40, 0x00], ['2'] = [0x42, 0x61, 0x51, 0x49, 0x46], ['3'] = [0x21, 0x41, 0x45, 0x4B, 0x31],
        ['4'] = [0x18, 0x14, 0x12, 0x7F, 0x10], ['5'] = [0x27, 0x45, 0x45, 0x45, 0x39], ['6'] = [0x3C, 0x4A, 0x49, 0x49, 0x30],
        ['7'] = [0x01, 0x71, 0x09, 0x05, 0x03], ['8'] = [0x36, 0x49, 0x49, 0x49, 0x36], ['9'] = [0x06, 0x49, 0x49, 0x29, 0x1E],
        ['-'] = [0x08, 0x08, 0x08, 0x08, 0x08],
    };

    // Characters it has no letter for are left blank.
    public static UnityEngine.Sprite? FromText(string text)
    {
        var pixels = new Color32[Width * Height];
        int columns = Math.Max(1, text.Length * 6 - 1);
        int scale = Math.Clamp((Width - 32) / columns, 1, 14);
        int left = (Width - columns * scale) / 2, top = (Height + 7 * scale) / 2;   // rows count from the bottom
        for (int i = 0; i < text.Length; i++)
        {
            if (!Font.TryGetValue(char.ToUpperInvariant(text[i]), out byte[]? glyph)) continue;
            for (int col = 0; col < 5; col++)
                for (int row = 0; row < 7; row++)
                {
                    if ((glyph[col] >> row & 1) == 0) continue;
                    int x = left + (i * 6 + col) * scale, y = top - (row + 1) * scale;
                    if (x < 0 || x + scale > Width) continue;
                    for (int line = y; line < y + scale; line++)
                        pixels.AsSpan(line * Width + x, scale).Fill(new Color32(255, 255, 255));
                }
        }
        return VendoApps.MakeSprite(Width, Height, pixels);
    }
}
