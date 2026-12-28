using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using H3Lib.Unity;
using App = H3Game.Footlong.VendOS.App;
using ConfiguR = H3Game.Footlong.VendOS.ConfiguR.ConfiguR;
using FivR = H3Game.Footlong.VendOS.FivR.FivR;
using AppState = H3Game.Footlong.VendOS.VendOS_AppState;
using HeaderBar = H3Game.Footlong.VendOS.Header.HeaderBar;
using NavigateDelegate = H3Game.Footlong.VendOS.VendOS_NavigateDelegate;
using VendOS = H3Game.Footlong.VendOS.VendOS;
using WikiState = H3Game.Footlong.VendOS.WienRpedia.WienRpedia_WikiAppState;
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
// another app. Only the button, toggle, slider and scrollbar come from the game's ConfiguR app.
public abstract unsafe class VendoApp(string name, Color color)
{
    public string Name { get; } = name;
    public Color Color { get; } = color;

    // The vendo this instance is on, and the game's side of the app. Usable from Build on, for as long
    // as the vendo exists (Alive); it goes when its scene does.
    public VendOS VendOS => new(Living(_vendos));
    public App App => new(Living(_app));
    public bool Alive => Ui.IsAlive(_vendos) && Ui.IsAlive(_app);

    GcHandle? _vendos, _app;

    static nint Living(GcHandle? handle) =>
        Ui.IsAlive(handle) ? handle!.Target : throw new InvalidOperationException("this app's vendo is not there");

    // Saved settings, shared by this app on every vendo: <ModData>/<name in lower case>.cfg unless
    // you override SettingsFile. Controls made with a key load and save themselves.
    public Config Settings => Config.Shared(ModData.Combine(SettingsFile));
    protected virtual string SettingsFile => Name.ToLowerInvariant() + ".cfg";

    // The launcher button's picture. Default: icons/<Name>.png in the mod's project folder, or the name
    // in block letters if there is none.
    protected virtual UnityEngine.Sprite? MakeIcon() => VendoIcon.BuiltIn(Name, GetType().Assembly) ?? VendoIcon.FromText(Name);

    // Fill the first page. Runs once per vendo, just before the vendo starts.
    protected abstract void Build(VendoPage page);

    // Shows this app on its vendo.
    public void Open() => VendOS.NavigateAppState(App, 0);

    // --- pages -----------------------------------------------------------------------------------
    //
    // The vendo keeps a history for its Back and Forward buttons: an app, and a state object that says
    // where in the app. Our pages go in there too. A state must be one of the game's own classes; the
    // wiki's just holds a string, which for us is the page's number.

    const string PageMark = "h3lib page ";

    readonly List<VendoPage> _pages = [];
    VendoPage? _next;   // chosen while another app was open
    GcHandle? _pageRoot;
    VendoKeyboard? _keyboard;

    // The page on show. Opening the app from the home screen starts at the first one.
    public VendoPage Page { get; private set; } = null!;

    // Another page, with a heading and a Back button at the top. Show opens it.
    protected VendoPage NewPage(string title)
    {
        VendoPage page = MakePage();
        page.Visible = false;
        VendoGroup top = page.Row();
        top.Button("< Back", Back, 60);
        top.Title(title);
        return page;
    }

    // Goes to a page; the vendo's Back button returns from it. If another app is open, that one stays,
    // and yours starts at this page when it is opened.
    public void Show(VendoPage page)
    {
        if (VendOS.CurrentApp != App)
        {
            _next = page;
            Switch(page);
        }
        else if (page != Page)
            VendOS.NavigateAppState(App, WikiAppState(PageMark + _pages.IndexOf(page)));
    }

    // Opens a keyboard to change a text. done gets the new text, unless the player goes back instead.
    public void AskText(string title, string text, Action<string> done, int maxLength = 100)
    {
        if (_keyboard == null)
        {
            VendoPage page = MakePage();
            page.Visible = false;
            _keyboard = new VendoKeyboard(this, page);
        }
        _keyboard.Ask(title, text, done, maxLength);
        Show(_keyboard.Page);
    }

    // To the page Show was called from, like the vendo's Back button, but never out of the app.
    public void Back()
    {
        if (PreviousApp() == App) VendOS.NavigateBackward();
        else Show(_pages[0]);
    }

    // The app that the vendo's Back button would go to.
    App? PreviousApp()
    {
        nint history = VendOS._historyBackward;
        if (history == 0) return null;
        Il2CppClass stack = Il2Cpp.ClassOf(history);
        int count = stack.Field("_size").Get<int>(history);
        nint states = stack.Field("_array").GetObject(history);
        return count == 0 ? null : AppState.From(Il2Cpp.ArrayData<nint>(states)[count - 1])?.App;
    }

    static nint WikiAppState(string text)
    {
        nint state = WikiState.GameClass.New();
        WikiState.GameClass.Method(".ctor", "System.String").Invoke(state, Il2Cpp.String(text));
        return state;
    }

    // The vendo went somewhere, by any button.
    void Navigated(AppState? to)
    {
        if (to == null || !Alive || to.App != App) return;
        VendoPage page = _next ?? _pages[0];
        _next = null;
        if (to.State != 0 && Il2Cpp.ClassOf(to.State).Ptr == WikiState.GameClass.Ptr
            && new WikiState(to.State).Page is { } text && text.StartsWith(PageMark))
            page = _pages[int.Parse(text.AsSpan(PageMark.Length))];
        Switch(page);
        page.OnShown();
    }

    void Switch(VendoPage page)
    {
        Page.Visible = false;
        page.Visible = true;
        Page = page;
    }

    VendoPage MakePage()
    {
        var root = new UnityEngine.UI.Image(Living(_pageRoot));
        var page = new VendoPage(this, root.transform!, Templates(VendoApps.Container(VendOS)!));
        _pages.Add(page);
        return page;
    }

    // --- registering -----------------------------------------------------------------------------

    static readonly object registering = new();
    static volatile Func<VendoApp>[] registered = [];   // replaced, never changed: a vendo may be starting
    static delegate* unmanaged<nint, nint, void> origStart;

    // Adds the app to every vendo that starts from now on. Call from OnLoad.
    public static void Register<T>() where T : VendoApp, new()
    {
        VendoApps.Init();
        lock (registering)
        {
            registered = [.. registered, () => new T()];
            if (MonoLayer.Active)
            {
                if (registered.Length == 1) Hook.Before(VendOS.Methods.Start, (VendOS vendos) => AddApps(vendos));
            }
            else if (origStart == null)
                Hook.Install(VendOS.Methods.Start,
                    (delegate* unmanaged<nint, nint, void>)&StartHook, o => origStart = (delegate* unmanaged<nint, nint, void>)o);
        }
    }

    [UnmanagedCallersOnly]
    static void StartHook(nint self, nint method)
    {
        // Before the original: VendOS collects its apps while it starts.
        AddApps(self);
        Original.Run(VendOS.Methods.Start, (nint)origStart, self);
    }

    static void AddApps(nint self)
    {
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
    }

    // --- building --------------------------------------------------------------------------------

    void AddTo(VendOS vendos)
    {
        UnityEngine.Transform? container = VendoApps.Container(vendos);
        if (container == null) return;
        // The mark tells our own app from another mod's with the same name, which we leave alone.
        string mark = "Background " + GetType().FullName;
        if (VendoApps.Find(container, Name) is { } there)
        {
            if (VendoApps.Find(there, mark) == null) return;
            // Someone (Sandbox Vendo) copied a vendo that already had our app. The game copies what it
            // looks like, but not what its buttons do.
            Log.Info($"replacing the copied {Name} app");
            UnityEngine.Object.DestroyImmediate(there.gameObject);
        }
        FivR? model = FivR.From(container.GetComponentInChildren(FivR.GameClass.TypeObject, true));
        if (model == null)
        {
            // The settings panel in a new save's first room is a VendOS too, without the apps.
            Log.Info($"not a real vendo (no FivR app); {Name} not added");
            return;
        }
        _vendos = GcHandle.Weak(vendos);

        // Built switched off, so that nothing runs until it is complete.
        UnityEngine.GameObject go = Ui.NewObject(Name, container);
        using var keep = new GcHandle(go);   // only we know it for now
        go.SetActive(false);
        try
        {
            AddCanvas(go, model);
            var app = new App(go.AddComponent(App.GameClass.TypeObject)!);
            _app = GcHandle.Weak(app);
            VendoApps.SetNameColor(app, Name, Color);
            // Lists the game expects to exist. FivR's own are empty and only read.
            app._raycasters = model._raycasters;
            app._unlockedGameModeDefinitions = model._unlockedGameModeDefinitions;
            app._unlockedSceneDefinitions = model._unlockedSceneDefinitions;
            app._appIcon = MakeIcon();

            UnityEngine.UI.Image background = Ui.NewImage(mark, go.transform!, new Color(0.09f, 0.10f, 0.12f));
            Ui.Fill(background.transform!);
            _pageRoot = GcHandle.Weak(background);
            Build(Page = MakePage());
            vendos.add_Navigated(new NavigateDelegate(GameDelegate.TwoObjects(NavigateDelegate.GameClass, vendos,
                HeaderBar.Methods.VendOSOnNavigated, (_, to) => Navigated(AppState.From(to)))));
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
        if (handler?._canvases == null) return;
        // Without destroyed ones, such as a copied app we replaced.
        var canvases = new List<UnityEngine.Canvas?>();
        foreach (UnityEngine.Canvas? canvas in handler._canvases)
            if (canvas != null && UnityEngine.Object.IsNativeObjectAlive(canvas)) canvases.Add(canvas);
        canvases.Add(UnityEngine.Canvas.From(go.GetComponent(UnityEngine.Canvas.GameClass.TypeObject)));
        handler._canvases = GameArray.Of(UnityEngine.Canvas.GameClass, UnityEngine.Canvas.From, canvases);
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
