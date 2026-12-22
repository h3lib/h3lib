using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using H3Lib;
using H3Lib.Unity;
using Time = H3Game.UnityEngine.Time;

namespace Timr;

// TIMR: a shot timer on the vendo. There is one timer; every vendo shows it, and it keeps running when
// the player walks away from the vendo.
public sealed class TimrMod : Mod
{
    static readonly ShotTimer timer = new();
    static readonly GunWatch guns = new();
    static readonly Random random = new();
    static GameSound? startBeep, parBeep;
    static double lastFrameTime;
    static int nextClock;

    protected override void OnLoad()
    {
        VendoApp.Register<TimrApp>();
        GameLoop.EveryFrame(Update);
    }

    public static ShotTimer Timer => timer;
    public static double Now => Time.realtimeSinceStartupAsDouble;
    static Config Settings => Config.Shared(ModData.Combine("timr.cfg"));

    public static void Start()
    {
        if (startBeep == null) LoadBeeps();
        double delay = Settings.Get("delay", "Random") switch
        {
            "None" => 0,
            "3 s" => 3,
            _ => 2 + random.NextDouble() * 3,
        };
        guns.Reset();
        timer.Start(Now, delay, Settings.GetFloat("par", 0), Settings.GetInt("shots", 0));
        Log.Info($"started, beep in {TimrApp.Seconds(delay)} s");
        TimrApp.ShowAll();
    }

    public static void Stop()
    {
        timer.Stop(Now);
        TimrApp.ShowAll();
    }

    static void LoadBeeps()
    {
        string folder = ModData.Combine("Mods/timr");
        Directory.CreateDirectory(folder);
        GameSound Tone(string name, float hertz, float seconds)
        {
            string path = $"{folder}/{name}.wav";
            if (!File.Exists(path)) GameSound.WriteTone(path, hertz, seconds);
            return GameSound.Load(path);
        }
        startBeep = Tone("start", 2400, 0.35f);
        parBeep = Tone("par", 1800, 0.35f);
    }

    static void Update()
    {
        double now = Now;
        if (timer.State is State.Waiting or State.Running)
        {
            int frame = Time.frameCount;
            // A gun may have fired after we looked in the last frame.
            if (guns.NewShot(frame) is { } shot)
            {
                timer.Shot(shot < frame ? lastFrameTime : now);
                Log.Info(timer.State == State.TooEarly ? "shot before the beep" : $"shot {timer.Shots.Count} at {TimrApp.Seconds(timer.Shots[^1])}");
                TimrApp.ShowAll();
            }
            Signal signal = timer.Tick(now);
            if (signal != Signal.None)
            {
                (signal == Signal.Start ? startBeep : parBeep)!.Play(Settings.GetFloat("volume", 50) / 100);
                Log.Info($"beep: {signal}");
                TimrApp.ShowAll();
            }
            else if (timer.State == State.Running && frame >= nextClock)
            {
                nextClock = frame + 7;   // ten times a second is plenty to read
                TimrApp.ShowClock();
            }
        }
        lastFrameTime = now;
    }
}

public sealed class TimrApp : VendoApp
{
    const string Gray = "<color=#AAAAAA>", Yellow = "<color=#FFC857>";
    const int MostListed = 60;

    static readonly List<TimrApp> all = [];

    VendoText _clock = null!, _status = null!, _shots = null!;
    VendoButton _button = null!;

    public TimrApp() : base("TIMR", new Color(0.80f, 0.16f, 0.22f)) { }

    protected override void Build(VendoPage page)
    {
        VendoGroup top = page.Row();
        _button = top.Button("Start", () =>
        {
            if (TimrMod.Timer.State is State.Waiting or State.Running) TimrMod.Stop();
            else TimrMod.Start();
        }, 90);
        VendoPage settings = NewPage("Timer settings");
        top.Button("Settings", () => Show(settings), 90);
        _clock = top.Text("", 30);
        _status = page.Text("");

        VendoGroup grid = settings.Grid();
        grid.Choice("Beep after", ["None", "3 s", "Random"], "delay", "Random");
        grid.Slider("Stop after shots", 0, 30, "shots", 0, whole: true);
        grid.Slider("Par time", 0, 60, "par", 0, whole: true);
        grid.Slider("Volume", 0, 100, "volume", 50, whole: true);
        settings.Text($"{Gray}Random is 2 to 5 seconds. Par time gives a second beep that many seconds after the first.\n0 turns a setting off.</color>", 8);

        _shots = page.Text("");
        all.RemoveAll(a => !a.Alive);
        all.Add(this);
        ShowEverything();
    }

    public static void ShowAll()
    {
        foreach (TimrApp app in all.Where(a => a.Alive)) app.ShowEverything();
    }

    public static void ShowClock()
    {
        string text = ClockText();
        foreach (TimrApp app in all.Where(a => a.Alive && a.App.IsCurrentApp)) app._clock.Text = text;
    }

    // Digits of one width, so that the clock doesn't wobble.
    static string ClockText() => $"<mspace=0.6em>{Seconds(TimrMod.Timer.Clock(TimrMod.Now))}</mspace>";

    void ShowEverything()
    {
        ShotTimer t = TimrMod.Timer;
        _button.Label = t.State is State.Waiting or State.Running ? "Stop" : "Start";
        _clock.Text = ClockText();
        _status.Text = t.State switch
        {
            State.Waiting => $"{Yellow}Wait for the beep...</color>",
            State.Running => "Shoot!",
            State.TooEarly => $"{Yellow}You fired before the beep. Press Start to try again.</color>",
            State.Done => Summary(t),
            _ => "Press Start, wait for the beep and shoot. Only guns in your hands count.",
        };
        _shots.Text = ShotList(t);
    }

    static string Summary(ShotTimer t)
    {
        if (t.Shots.Count == 0) return "No shots.";
        string s = $"{t.Shots.Count} {(t.Shots.Count == 1 ? "shot" : "shots")}, first at {Seconds(t.Shots[0])}";
        if (t.BestSplit is { } best) s += $", fastest split {Seconds(best)}, average {Seconds(t.AverageSplit!.Value)}";
        return s;
    }

    // Three to a line: number, time, split.
    static string ShotList(ShotTimer t)
    {
        var s = new StringBuilder();
        int first = Math.Max(0, t.Shots.Count - MostListed);
        for (int i = first; i < t.Shots.Count; i++)
        {
            int column = (i - first) % 3;
            if (column == 0 && i > first) s.Append('\n');
            s.Append($"<pos={column * 33}%>{Gray}{i + 1}</color>  <b>{Seconds(t.Shots[i])}</b>");
            if (i > 0) s.Append($"  {Gray}+{Seconds(t.Split(i))}</color>");
        }
        return s.ToString();
    }

    public static string Seconds(double s) => s.ToString("0.00", CultureInfo.InvariantCulture);
}
