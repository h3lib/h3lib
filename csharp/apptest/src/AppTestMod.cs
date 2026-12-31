using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using H3Lib;
using H3Lib.Unity;
using App = H3Game.Footlong.VendOS.App;
using VendOS = H3Game.Footlong.VendOS.VendOS;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// The app under test.
sealed class DemoApp : VendoApp
{
    public static readonly List<DemoApp> All = new();
    public int Pressed, MainShown, SecondShown;
    public VendoButton? Press, Throws, More;
    public VendoText? Status, Hidden;
    public VendoToggle? Switch;
    public VendoSlider? Free;
    public VendoChoice? Pick;
    public VendoInput? Callsign;
    public VendoPage? Main, Second;
    public readonly List<string> Heard = new();

    // Not TESTR: a vendo takes one app of a name, and that is the TESTR mod's.
    public DemoApp() : base("DEMO", new Color(0.85f, 0.35f, 0.15f)) => All.Add(this);

    protected override void Build(VendoPage page)
    {
        Main = page;
        page.Shown += () => MainShown++;
        page.Title("Test app");
        page.Text("Built from nothing with <b>H3Lib</b>. This line is long on purpose, to see whether text wraps at the edge of the page and whether what comes after it moves down to make room for it.");
        Hidden = page.Text("Hidden text: this must not show.");
        Hidden.Visible = false;
        Status = page.Text("Not pressed yet.");
        VendoGroup row = page.Row();
        Press = row.Button("Press me", () => Status!.Text = $"Pressed {++Pressed} times.");
        Throws = row.Button("Throws", () => throw new InvalidOperationException("on purpose"), 80);
        row.Button("Off", () => Heard.Add("disabled button"), 60).Enabled = false;

        VendoGroup grid = page.Grid();
        Switch = grid.Toggle("Infinite ammo", "infinite_ammo", false, on => Heard.Add($"switch {on}"));
        Free = grid.Slider("Gravity", 0, 2, "gravity", 1, v => Heard.Add($"slider {v.ToString("F2", CultureInfo.InvariantCulture)}"));
        Pick = grid.Choice("Speed", ["Slow", "Normal", "Fast"], "speed", "Normal", i => Heard.Add($"choice {i}"));
        grid.Slider("Count", 0, 10, 4, _ => { }, whole: true);

        Callsign = page.Input("Callsign", "callsign", "", s => Heard.Add($"text {s}"));
        page.Image(VendoIcon.FromText("PICTURE"), 256, 64);
        Second = NewPage("Second page");
        Second.Shown += () => SecondShown++;
        Second.Text("Its own page, with a Back button.");
        More = page.Button("Second page", () => Show(Second));
        page.Text("The end.");
    }
}

// To fill the home screen: apptest.cfg "apps=30" adds APP1 to APP30.
sealed class FillerApp : VendoApp
{
    public static int Count;
    static int made;

    public FillerApp() : base($"APP{made++ % Count + 1}", new Color(0.2f, 0.4f, 0.7f)) { }

    protected override void Build(VendoPage page) => page.Title(Name);
}

// Opens the app on the hub vendo by clicking, clicks its buttons, and takes pictures of the vendo
// (<ModData>/apptest-*.png). Clicks go through the vendo's own "shoot the screen" code, so they pass
// the canvas and raycasters like a real one.
public sealed unsafe class AppTestMod : Mod
{
    static delegate* unmanaged<nint, nint, void> origUpdate;
    static int frame;
    static bool done;
    static string only = "";   // apptest.cfg "only=hands,parts": just those of RunSlow, to try a new test quickly

    protected override void OnLoad()
    {
        // apptest.cfg "gc=on": the game's garbage collector starts while mods load, which is rare otherwise.
        if (Config.Load(ModData.Combine("apptest.cfg")).GetBool("gc", false))
        {
            Log.Info($"collecting; thread known to the game: {Il2Cpp.Api.thread_current() != 0}");
            for (int i = 0; i < 3; i++) Il2Cpp.Api.gc_collect(2);
            Log.Info("collected");
        }
        // As if the player had changed one setting before.
        File.WriteAllText(ModData.Combine("demo.cfg"), "# keep me\ngravity = 0.5\nmotto = hello there\n");
        VirtualHooks.InstallEarly();
        SoundTests.OnLoad();
        VendoApp.Register<DemoApp>();
        FillerApp.Count = Config.Load(ModData.Combine("apptest.cfg")).GetInt("apps", 0);
        for (int i = 0; i < FillerApp.Count; i++) VendoApp.Register<FillerApp>();
        press = Config.Load(ModData.Combine("apptest.cfg")).Get("press");
        only = Config.Load(ModData.Combine("apptest.cfg")).Get("only");
        vendo2 = Config.Load(ModData.Combine("apptest.cfg")).GetInt("vendo", 1) == 2;
        if (Pc.Is) Pc.Start(Frame);
        else Hook.Install(H3Game.Footlong.Player.Methods.Update, (delegate* unmanaged<nint, nint, void>)&UpdateHook, o => origUpdate = (delegate* unmanaged<nint, nint, void>)o);
        GameLoop.EveryFrame(() => frames++);
        GameLoop.EveryFrame(() => { failing++; throw new InvalidOperationException("on purpose, every frame"); });
        GameLoop.EveryFrame(() => framesAfter++);
        Moments.Listen();
        Buttons.Listen();
        Sosigs.Listen();
        Weenies.Listen();
        Fixes.Listen();
        GunTests.Listen();
        ItemEvents.Listen();
        PlayerTests.Listen();
        Wrist.Listen();
        WristPages.Listen();
        Tasks.Listen();
        Guesses.Listen();
        GunGuesses.Listen();
        LevelTests.Listen(Check, name => PhotoHere(name), () => { done = true; Log.Info($"app test done, {failed} failed"); });
        Log.Info("hooked");
    }

    static int frames, failing, framesAfter;

    [UnmanagedCallersOnly]
    static void UpdateHook(nint self, nint method)
    {
        origUpdate(self, method);
        Frame();
    }

    static void Frame()
    {
        if (done || LevelTests.On) return;
        demo ??= vendo2 ? DemoApp.All.Where(a => a.Alive).Skip(1).LastOrDefault() : DemoApp.All.Find(a => a.Alive);
        if (demo == null) return;
        try
        {
            if (only != "")
            {
                if (++frame == 60) RunSlow(demo.VendOS);
            }
            else if (press == "") Step(++frame);
            else PressStep(++frame);
        }
        catch (Exception e)
        {
            Log.Error($"step {frame}", e);
        }
    }

    static DemoApp? demo;

    // apptest.cfg "press=APP|step|step...": instead of the usual test, opens that app (any mod's) and does
    // the steps, logging and photographing the app after each. A step is a text, to press the button in
    // the same row, or text>number, to move the slider with that label. !grab puts a loaded gun in the
    // right hand, !shoot fires it and "!shoot other" fires one that isn't held.
    // =On presses exactly that text, such as one side of a switch. "!grab bolt" takes a self-loading gun,
    // and !gun logs its numbers.
    // !message shows two messages and !look points the camera at the pop-up.
    // !Back and !Forward press the vendo's buttons; "!set testr.cfg gravity 2" changes a settings file.
    // vendo=2 does it on the second vendo (Sandbox Vendo's copy) instead of the first.
    static string press = "";
    public static bool Pressing => press != "";
    static bool vendo2;

    static void PressStep(int n)
    {
        VendOS os = demo!.VendOS;
        // The game switches a vendo's screen off while the player isn't near it.
        if (!os.gameObject!.activeSelf)
        {
            Log.Info("the screen was off; switching it on");
            os.gameObject.SetActive(true);
        }
        if (n % 40 != 0) return;
        string[] steps = press.Split('|');
        UnityEngine.Transform? app = VendoApps.Find(os._appContainer!, steps[0]);
        if (app == null) throw new InvalidOperationException($"no app {steps[0]}");
        int step = n / 80 - 1;   // -1 camera, 0 open, then the steps
        if (n % 80 == 0)
        {
            if (step >= 0) Announce(step + 1, steps.Length, steps[0], step == 0 ? "opening the app" : $"pressing '{steps[step]}'");
            if (step == 0)
            {
                StartCamera(os);
                os.NavigateAppState(new App(app.GetComponent(App.GameClass.TypeObject)!), 0);
                Check($"{steps[0]} appears once among the launchers", Launchers(os).Count(l => l._app?._appName == steps[0]) == 1);
            }
            else if (step > 0) DoStep(os, app, steps[step]);
        }
        else if (step >= 0)
        {
            Log.Info($"step {step}{(step > 0 ? " " + steps[step] : "")}:");
            foreach (H3Game.TMPro.TMP_Text t in Texts(app)) Log.Info($"  | {t.text}");
            Shot($"step{step}");
            if (step < steps.Length - 1) return;
            Log.Info("app test done, pressed");
            done = true;
        }
    }

    static void DoStep(VendOS os, UnityEngine.Transform app, string step)
    {
        if (step[0] == '!')
        {
            if (step.StartsWith("!set "))
            {
                string[] set = step.Split(' ', 4);
                Config file = Config.Shared(ModData.Combine(set[1]));
                file.Set(set[2], set[3]);
            }
            else if (step is "!Back" or "!Forward") ClickHeader(os, step[1..]);
            else if (step == "!grab") Guns.Grab();
            else if (step == "!grab bolt") Guns.Grab(bolt: true);
            else if (step == "!gun") Guns.Describe();
            else if (step == "!shoot") Guns.Shoot(held: true);
            else if (step == "!shoot other") Guns.Shoot(held: false);
            else if (step == "!message") Messages.Show(Check);
            else if (step == "!look") Messages.Look(camera!, Check);
            else throw new ArgumentException($"unknown step {step}");
            return;
        }
        if (step[0] == '=')
        {
            Click(os, Texts(app).First(t => t.text == step[1..]).transform!);
            return;
        }
        string[] slide = step.Split('>');
        UnityEngine.Transform at = Texts(app).First(t => t.text!.Contains(slide[0])).transform!;
        if (slide.Length == 1)
        {
            UnityEngine.Transform button = at.parent!.GetChild(0)!;
            Vector3 c = os.transform!.InverseTransformPoint(Center(button));
            Log.Info($"clicking '{button.name}' at {F(c.x)}, {F(c.y)} on '{os.transform.parent?.name}/{os.name}', handler {os._shootUIHandler!.name} enabled {os._shootUIHandler.isActiveAndEnabled}");
            Click(os, button);
            return;
        }
        nint slider = at.parent!.gameObject!.GetComponentInChildren(UnityEngine.UI.Slider.GameClass.TypeObject, true);
        new UnityEngine.UI.Slider(slider).value = float.Parse(slide[1], CultureInfo.InvariantCulture);
    }

    // What is on show.
    static List<H3Game.TMPro.TMP_Text> Texts(UnityEngine.Transform app)
    {
        nint a = app.gameObject!.GetComponentsInternal(H3Game.TMPro.TMP_Text.GameClass.TypeObject, true, true, false, false, 0);
        return GameArray<H3Game.TMPro.TMP_Text?>.From(a, GameItem.Object(H3Game.TMPro.TMP_Text.From))!.Select(t => t!).ToList();
    }

    static int failed;

    // tools/test-window.ps1 shows these.
    public static void Announce(int step, int of, string name, string about) => Log.Info($"now testing {step}/{of} {name}: {about}");

    // The steps before RunSlow's in a full run, and how many there are in all.
    const int VendoSteps = 3, AllSteps = VendoSteps + 19;

    static void Check(string what, bool ok)
    {
        if (!ok) failed++;
        Log.Info($"{(ok ? "ok" : "FAILED")}: {what}");
    }

    static string Heard()
    {
        string all = string.Join(", ", demo!.Heard);
        demo.Heard.Clear();
        return all;
    }

    // Something every 40 frames, so clicks and layout have settled by the next step.
    static void Step(int n)
    {
        if (n % 40 != 0) return;
        DemoApp d = demo!;
        VendOS os = d.VendOS;
        UnityEngine.UI.Button Launcher() => new(Launchers(os).First(l => l._app == d.App).GetComponent(UnityEngine.UI.Button.GameClass.TypeObject)!);
        switch (n / 40)
        {
            case 1: Announce(1, AllSteps, "library", "hooks, lists, events, saving and tasks, without the vendo"); break;
            case 2:
                StartCamera(os);
                StructHooks.Run(Check);
                EasyHooks.Run(Check);
                VirtualHooks.Run(os, d.App, Check);
                Lists.Run(os, Check);
                References.Run(os, Check);
                Events.Run(os, Check);
                Moments.Run(Check);
                Buttons.Run(Check);
                Things.Run(Check);
                Sosigs.Run(Check);
                Fixes.Run(Check);
                Saving.Run(Check);
                Tasks.Run(Check);
                Check($"every frame: {frames} times, a failing one {failing}, one after it {framesAfter}", frames > 100 && failing == 1 && framesAfter == frames);
                d.MainShown = 0;
                break;
            case 3:
                Announce(2, AllSteps, "vendo app", "clicking through the DEMO app: buttons, sliders, pages, Back and Forward, saved settings");
                Shot("home");
                if (FillerApp.Count > 0)
                {
                    DescribeHome(os);
                    done = true;
                    Log.Info("app test done, home screen");
                    break;
                }
                Click(os, Launcher().transform!); break;
            case 4:
                Check("clicking the launcher opens the app", d.App.IsCurrentApp);
                Check($"Shown ran {d.MainShown} and {d.SecondShown} times", d.MainShown == 1 && d.SecondShown == 0);
                Shot("app");
                Click(os, d.Press!.Component.transform!);
                break;
            case 5:
                Check($"clicking the button: '{d.Status!.Text}'", d.Pressed == 1);
                Check("starts at the top", d.Main!.Scroll < 0.01f);
                Check("hidden item", !d.Hidden!.Visible);
                d.Throws!.Component.onClick!.Invoke();
                Click(os, d.Switch!.Component._onButton!.transform!);
                break;
            case 6:
                Check($"clicking On: value {d.Switch!.Value}, heard '{string.Join(", ", d.Heard)}'", d.Switch.Value && Heard() == "switch True");
                d.Free!.Component.Slider!.value = 1.5f;
                d.Pick!.Component.Slider!.value = 2;
                break;
            case 7:
                Check($"sliders: {d.Free!.Value} {d.Pick!.Index}, heard '{string.Join(", ", d.Heard)}'",
                    d.Free.Value == 1.5f && d.Pick.Index == 2 && Heard() == "slider 1.50, choice 2");
                Shot("changed");
                Check($"slider label '{d.Free.Component.Label!.text}'", d.Free.Component.Label.text == "Gravity: 1.5");
                Vector3 handle = Center(d.Pick.Component.Slider!.handleRect!), name = Center(d.Pick.Component._optionsContainer!.GetChild(2)!);
                Vector3 off = handle - name;
                float along = MathF.Abs(off.x * os.transform!.right.x + off.y * os.transform.right.y + off.z * os.transform.right.z) / os.transform.lossyScale.x;
                Check($"choice handle is {along:F1} units beside its name", along < 4);
                foreach (DemoApp other in DemoApp.All.Where(a => a != d && a.Alive))
                    Check($"the other vendo follows: {other.Switch!.Value} {other.Free!.Value} {other.Pick!.Index}, heard '{string.Join(", ", other.Heard)}'",
                        other.Switch.Value && other.Free.Value == 1.5f && other.Pick.Index == 2 && other.Heard.Count == 0);
                d.Main!.Scroll = 1;
                break;
            case 8:
                Check($"scrolled to {d.Main!.Scroll}", d.Main.Scroll > 0.99f);
                Shot("scrolled");
                Click(os, d.More!.Component.transform!);
                break;
            case 9:
                Check("second page", d.Page == d.Second && d.Second!.Visible && !d.Main!.Visible);
                Shot("second");
                ClickHeader(os, "Back");
                break;
            case 10:
                Check("the vendo's Back button goes back a page", OnPage(d, d.Main!));
                ClickHeader(os, "Forward");
                break;
            case 11:
                Check("the vendo's Forward button goes to it again", OnPage(d, d.Second!));
                d.Back();
                break;
            case 12:
                Check("our own Back", OnPage(d, d.Main!));
                ClickHeader(os, "Back");
                break;
            case 13:
                Check("Back on the first page leaves the app", !d.App.IsCurrentApp);
                d.Open();
                d.Show(d.Second!);
                Check("Show right after Open", OnPage(d, d.Second!));
                os.NavigateHome();
                d.Open();
                Check("opened again: first page", OnPage(d, d.Main!));
                os.NavigateHome();
                d.Show(d.Second!);
                Check("Show doesn't open the app", !d.App.IsCurrentApp);
                d.Open();
                Check("but it starts at that page", OnPage(d, d.Second!));
                d.Back();
                Check("our Back stays in the app", OnPage(d, d.Main!));
                // Clicked, Forward, Show, and Open after Show from elsewhere.
                Check($"the second page's Shown ran {d.SecondShown} times", d.SecondShown == 4);
                Config saved = Config.Load(ModData.Combine("demo.cfg"));
                Check($"saved: {string.Join(" ", saved.Values)}", saved.GetBool("infinite_ammo", false) && saved.GetFloat("gravity", 0) == 1.5f && saved.Get("speed") == "Fast");
                Check("comment kept", File.ReadAllText(ModData.Combine("demo.cfg")).StartsWith("# keep me"));
                os.NavigateHome();
                break;
            case 14:
                Announce(3, AllSteps, "keyboard", "typing a text on the vendo");
                d.Open();
                break;
            case 15:
                Check("Open()", d.App.IsCurrentApp);
                d.Callsign!.Button.Component.onClick!.Invoke();
                break;
            case 16: Shot("keyboard"); ClickKey(d, "Shift"); break;
            case 17: ClickKey(d, "H"); break;
            case 18: ClickKey(d, "3"); break;
            case 19: ClickKey(d, "x"); break;
            case 20: ClickKey(d, "Delete"); break;
            case 21: ClickKey(d, "Space"); break;
            case 22: ClickKey(d, "#+="); break;
            case 23: ClickKey(d, "<"); break;
            case 24: Shot("symbols"); ClickKey(d, "Done"); break;
            case 25:
                Check($"typed '{d.Callsign!.Text}', heard '{string.Join(", ", d.Heard)}'", d.Callsign.Text == "H3 <" && Heard() == "text H3 <");
                Check("Done goes back to the page", OnPage(d, d.Main!));
                Check("typed text on the other vendo", DemoApp.All.Where(a => a.Alive).All(a => a.Callsign!.Text == "H3 <"));
                d.Main!.Scroll = 1;
                break;
            case 26:
                Shot("typed");
                Check("typed text saved", Config.Load(ModData.Combine("demo.cfg")).Get("callsign") == "H3 <");
                RunSlow(os);
                done = true;
                break;
        }
    }

    static bool OnPage(DemoApp d, VendoPage page) =>
        d.App.IsCurrentApp && d.Page == page && d.Main!.Visible == (page == d.Main) && d.Second!.Visible == (page == d.Second);

    // How the launchers are laid out: every object from a launcher up to the vendo, with its components.
    static void DescribeHome(VendOS os)
    {
        var all = Launchers(os);
        foreach (var l in all)
        {
            Vector3 c = os.transform!.InverseTransformPoint(Center(l.transform!));
            Log.Info($"launcher {l._app?._appName} at {F(c.x)}, {F(c.y)} active {l.gameObject!.activeInHierarchy}");
        }
        for (UnityEngine.Transform? t = all[0].transform; t != null && t.Ptr != os.transform!.Ptr; t = t.parent)
        {
            Rect r = new UnityEngine.RectTransform(t).rect;
            nint a = t.gameObject!.GetComponentsInternal(UnityEngine.Component.GameClass.TypeObject, true, false, true, false, 0);
            var names = Enumerable.Range(0, (int)Il2Cpp.ArrayLength(a)).Select(i => Il2Cpp.ClassOf(Il2Cpp.ArrayData<nint>(a)[i]).Name);
            Log.Info($"'{t.name}' {F(r.width)} x {F(r.height)}, {t.childCount} children: {string.Join(", ", names)}");
        }
    }

    // A key of the keyboard on show, by its label.
    static void ClickKey(DemoApp d, string key)
    {
        string label = VendoText.Plain(key);
        Click(d.VendOS, Texts(d.App.transform!).First(t => t.text == label || t.text == $"<color=#7CFC7C>{label}</color>").transform!.parent!);
    }

    // Back, Forward or Exit, at the top of the vendo. Their texts are an icon and then the word.
    static void ClickHeader(VendOS os, string label)
    {
        UnityEngine.Transform apps = os._appContainer!;
        List<H3Game.TMPro.TMP_Text> texts = Texts(os.transform!.parent!).Where(t => !t.transform!.IsChildOf(apps)).ToList();
        H3Game.TMPro.TMP_Text? found = texts.Find(t => t.text!.TrimEnd().EndsWith(label, StringComparison.OrdinalIgnoreCase));
        if (found == null) throw new InvalidOperationException($"no {label} among: {string.Join(" | ", texts.Select(t => $"{t.transform!.parent?.name}/{t.name} '{t.text}'"))}");
        Click(os, found.transform!);
    }

    static H3Game.Footlong.VendOS.Home.AppLauncher[] Launchers(VendOS os)
    {
        nint a = os._appContainer!.gameObject!.GetComponentsInternal(H3Game.Footlong.VendOS.Home.AppLauncher.GameClass.TypeObject, true, true, true, false, 0);
        return Enumerable.Range(0, (int)Il2Cpp.ArrayLength(a)).Select(i => new H3Game.Footlong.VendOS.Home.AppLauncher(Il2Cpp.ArrayData<nint>(a)[i])).ToArray();
    }

    static void Click(VendOS os, UnityEngine.Transform t)
    {
        // The game finds what was hit through this camera.
        UnityEngine.Camera? eyes = os._shootUIHandler!._camera;
        Vector3 at = eyes == null ? default : eyes.WorldToViewportPoint(Center(t));
        Log.Info($"clicking {t.name}: in view at {F(at.x)}, {F(at.y)}, {F(at.z)} m away, camera {eyes?.name}");
        // It ignores clicks the player can't see. Someone at the PC can move the simulated player.
        if (eyes != null && (at.z <= 0 || at.x is < 0 or > 1 || at.y is < 0 or > 1))
            Check("the player has moved and can't see the screen, so this click won't work; RUN THE TEST AGAIN", false);
        os._shootUIHandler.SendClick(Center(t));
    }

    // Those that use the hands, move the player or take a while: one after another, once the vendo is done.
    static void RunSlow(VendOS os)
    {
        StartPhotos(os);
        (string Name, float Takes, string About, Action Run)[] tests =
        [
            ("guns", 8.5f, "loading and shooting an AK: fire rate, recoil, infinite ammo, then a revolver", () => GunTests.Run(Check)),
            ("held", 3, "which gun a hand holds when it has a magazine, what the player wears, loading a model of the game", () => HeldTests.Run(Check)),
            ("models", 3.5f, "our own models: a house behind the player, one to grab, one from disk, a big mesh", () => { Models.Run(Check); Photo(1.2f, "house", () => Models.Shown, 0.8f, Models.Remove); }),
            ("maps", 3.5f, "bumps and shine on our own models, and filling a loose magazine", () => { Maps.Run(Check); Photo(1.2f, "maps", () => Maps.Shown, 0.8f, Maps.Remove); }),
            ("sound", 5, "sounds at a place and on a thing, in the mod, and the game's own as they start", () => SoundTests.Run(Check)),
            ("wrist", 10, "the wrist menu: opening it and pressing what mods put there", () => { Wrist.Run(Check); Photo(4, "wrist", () => Wrist.Shown, 0.45f, () => { }); }),
            ("page", 10, "a settings page on the wrist menu: every kind of row, hiding one, saving", () => WristPages.Run(Check, name => Photo(0, name, () => Wrist.Shown, 0.45f, () => { }))),
            ("jobs", 12, "work in the background, work done only once, and self-tests", () => Jobs.Run(Check)),
            ("player", 6, "the player: position and health, and with damage=on being hurt and healed", () => PlayerTests.Run(Check)),
            ("world", 6, "spawning and finding things, and with damage=on explosions and hurting a Sosig", () => WorldTests.Run(Check)),
            ("guesses", 11, "the guide's guesses: doors, status effects, copying, autosave, settings, signs", () => Guesses.Run(Check)),
            ("more", 10, "the guide's guesses: Sosigs, gun parts, pausing and clearing up", () => MoreGuesses.Run(Check)),
            ("bullets", 13, "the guide's guesses: changing rounds, and real bullets into a Sosig", () => GunGuesses.Run(Check)),
            ("parts", 24, "the guide's guesses inside guns: chamber, magazine, trigger, bolt, gas port", () => GunPartTests.Run(Check)),
            ("hands", 22, "guns worked by hand: bolt-action, break-action, revolver cylinder", () => HandGunTests.Run(Check)),
            ("events", 8.5f, "events: picking up, dropping, guns appearing, magazines in and out", () => ItemEvents.Run(Check)),
            ("boards", 2, "the two boards beside the hub's stairs", () => Boards.Look(Check)),
            ("sosigs", 14, "the guide's guesses about Sosigs in the hub", () => SosigGuesses.Run(Check)),
            ("skills", 4, "setting a skill of one Sosig and of a whole kind", () => SkillTests.Run(Check)),
            ("weenies", 72, "weenies, the small drones: spawning, whose side they are on, speed, health, their end", () => Weenies.Run(Check, PhotoFrom)),
            ("buffs", Buffs.Seconds, "what each kind of weenie does for its own side: healing, shield, ammo, skills", () => Buffs.Run(Check, PhotoFrom)),
            ("helps", Buffs.HelpSeconds, "weenies that heal and arm the player", () => Buffs.Player(Check, PhotoFrom)),
            ("desk", 10.5f, "a desk of our own in the hub, with a guard in other colours and answers to choose", () => Desk.Run(Check, PhotoFrom)),
        ];
        if (only != "") tests = tests.Where(t => only.Split(',').Contains(t.Name)).ToArray();
        int before = only == "" ? VendoSteps : 0, step = before;
        float at = 0;
        foreach ((string name, float takes, string about, Action run) in tests)
        {
            int number = ++step;
            GameLoop.After(at, () =>
            {
                Announce(number, before + tests.Length, name, about);
                try
                {
                    run();
                }
                catch (Exception e)
                {
                    Log.Error("a slow test", e);
                    failed++;
                }
            });
            at += takes;
        }
        GameLoop.After(at, () => Log.Info($"app test done, {failed} failed"));
    }

    // --- pictures ------------------------------------------------------------------------------

    static UnityEngine.RenderTexture? target;
    static UnityEngine.Transform? camera;

    // A second camera straight in front of the vendo's screen.
    static void StartCamera(VendOS os)
    {
        UnityEngine.Transform screen = os.transform!;
        float height = 256 * screen.lossyScale.y;
        NewCamera(Center(screen) - screen.forward * (height * 1.25f), screen.rotation);
        Log.Info($"screen {F(height)} m high, camera at {camera!.position}");
    }

    // Draws into a texture.
    static void NewCamera(Vector3 position, Quaternion rotation)
    {
        nint rt = GcHandle.KeepForever(UnityEngine.RenderTexture.GameClass.New());
        int w = 1024, h = 576, depth = 24;
        UnityEngine.RenderTexture.GameClass.Method(".ctor", "System.Int32", "System.Int32", "System.Int32").Invoke(rt, Arg.Of(&w), Arg.Of(&h), Arg.Of(&depth));
        target = new UnityEngine.RenderTexture(rt);

        nint raw = UnityEngine.GameObject.GameClass.New();
        UnityEngine.GameObject.GameClass.Method(".ctor", "System.String").Invoke(raw, Il2Cpp.String("AppTestCamera"));
        var go = new UnityEngine.GameObject(raw);
        camera = go.transform;
        var cam = new UnityEngine.Camera(go.AddComponent(UnityEngine.Camera.GameClass.TypeObject)!);
        go.transform!.position = position;
        go.transform.rotation = rotation;
        cam.fieldOfView = 50;
        cam.nearClipPlane = 0.01f;
        cam.stereoTargetEye = UnityEngine.StereoTargetEyeMask.None;
        cam.targetTexture = target;
    }

    // What the player sees now, wherever they are.
    static void PhotoHere(string name) => PhotoAt(name, GamePlayer.Head!.position, GamePlayer.Head.rotation);

    static void PhotoFrom(string name, Vector3 from, Vector3 at)
    {
        Vector3 way = at - from;
        float yaw = MathF.Atan2(way.x, way.z) / 2, pitch = -MathF.Atan2(way.y, MathF.Sqrt(way.x * way.x + way.z * way.z)) / 2;
        PhotoAt(name, from, new Quaternion(MathF.Cos(yaw) * MathF.Sin(pitch), MathF.Sin(yaw) * MathF.Cos(pitch), -MathF.Sin(yaw) * MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch)));
    }

    static void PhotoAt(string name, Vector3 position, Quaternion rotation)
    {
        (UnityEngine.RenderTexture? t, UnityEngine.Transform? c) = (target, camera);
        NewCamera(position, rotation);
        UnityEngine.GameObject made = camera!.gameObject!;
        UnityEngine.RenderTexture into = target!;
        (target, camera) = (t, c);
        GameLoop.After(0.2f, () =>
        {
            UnityEngine.RenderTexture? before = target;
            target = into;
            Shot(name);
            target = before;
            UnityEngine.Object.Destroy(made);
        });
    }

    // Our icons on the vendo, which Unity could throw away between two scenes. The game's own are there to compare with.
    internal static void Icons(string when)
    {
        VendOS os = DemoApp.All.Last(a => a.Alive).VendOS;
        os.gameObject!.SetActive(true);
        Check($"{when}: an icon from a file", There(VendoIcon.BuiltIn("TESTR")));
        foreach (var l in Launchers(os))
        {
            bool there = There(l._app?._appIcon);
            if (l._app?._appName == "DEMO") Check($"{when}: the DEMO app's icon, on its launcher {There(l.AppLogo?.sprite)}", there && There(l.AppLogo?.sprite));
            else Log.Info($"{when}: {l._app?._appName}'s icon {there}");
        }
        StartCamera(os);
        GameLoop.After(0.3f, () => Shot("icons-" + when));

        static bool There(UnityEngine.Sprite? s) => s is not null && UnityEngine.Object.IsNativeObjectAlive(s) && s.texture is { } t && UnityEngine.Object.IsNativeObjectAlive(t);
    }

    static UnityEngine.RenderTexture? photoTarget;
    static UnityEngine.Transform? photoCamera;

    // Another one, for things that aren't on the vendo.
    static void StartPhotos(VendOS os)
    {
        (UnityEngine.RenderTexture? t, UnityEngine.Transform? c) = (target, camera);
        StartCamera(os);
        (photoTarget, photoCamera) = (target, camera);
        (target, camera) = (t, c);
    }

    // From behind the thing, looking the way it faces: that is the side to read a menu from.
    static void Photo(float when, string name, Func<UnityEngine.GameObject?> thing, float away, Action then) => GameLoop.After(when, () =>
    {
        if (thing() is not { } o)
        {
            Log.Info($"no picture of the {name}: it isn't there");
            return;
        }
        photoCamera!.position = o.transform!.position - o.transform.forward * away;
        photoCamera.rotation = o.transform.rotation;
        GameLoop.After(0.2f, () =>
        {
            UnityEngine.RenderTexture? before = target;
            target = photoTarget;
            Shot(name);
            target = before;
            then();
        });
    });

    static void Shot(string name)
    {
        UnityEngine.RenderTexture? before = UnityEngine.RenderTexture.active;
        UnityEngine.RenderTexture.active = target;
        nint raw = UnityEngine.Texture2D.GameClass.New();
        int w = 1024, h = 576, format = (int)UnityEngine.TextureFormat.RGBA32;
        bool mips = false;
        UnityEngine.Texture2D.GameClass.Method(".ctor", "System.Int32", "System.Int32", "UnityEngine.TextureFormat", "System.Boolean")
            .Invoke(raw, Arg.Of(&w), Arg.Of(&h), Arg.Of(&format), Arg.Of(&mips));
        var tex = new UnityEngine.Texture2D(raw);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        UnityEngine.RenderTexture.active = before;
        nint png = UnityEngine.ImageConversion.EncodeToPNG(tex);
        File.WriteAllBytes(ModData.Combine($"apptest-{name}.png"), new ReadOnlySpan<byte>(Il2Cpp.ArrayData<byte>(png), (int)Il2Cpp.ArrayLength(png)).ToArray());
        UnityEngine.Object.Destroy(tex);
        Log.Info($"picture {name}");
    }

    // The middle of a UI element in the world, wherever its pivot is.
    static Vector3 Center(UnityEngine.Transform t)
    {
        Rect r = new UnityEngine.RectTransform(t).rect;
        return t.TransformPoint(new Vector3(r.x + r.width / 2, r.y + r.height / 2, 0));
    }

    static string F(float v) => v.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
}
