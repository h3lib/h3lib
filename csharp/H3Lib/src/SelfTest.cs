using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using H3Game.Footlong.Content;
using H3Lib.Unity;
using GameObject = H3Game.UnityEngine.GameObject;
using Object = H3Game.UnityEngine.Object;

namespace H3Lib;

// Checks of your own mod that run inside the game, so you know that it works on Venture, RETUBED and Quest without trying
// everything by hand. Add them in OnLoad:
//
//   SelfTest.Add("a full magazine", async t =>
//   {
//       GameObject gun = t.Spawn("AK-74");
//       await t.Seconds(1);
//       t.Check("the gun is there", gun.activeInHierarchy);
//       t.Equal("the setting", 30, MyMod.Rounds);
//   });
//
// Players never see them: they run only when <ModData>/selftest.cfg says run=<mod id> (or run=all), once, after the game has
// put the player in its first scene. tools\self-test.ps1 writes that file for you and shows the outcome, which is also in the
// log and in <ModData>/selftest-<mod id>.txt. They run one after another, in the order you added them. New in 0.17.
public static class SelfTest
{
    const float Patience = 60;

    static readonly object adding = new();
    static readonly Dictionary<ModIdentity, List<(string Name, Func<SelfTestRun, GameTask> Test)>> tests = [];

    public static void Add(string name, Action<SelfTestRun> test) => Add(name, t => { test(t); return GameTask.Frames(0); });

    // One that waits. After a minute of game time it counts as failed, and the next one starts.
    public static void Add(string name, Func<SelfTestRun, GameTask> test)
    {
        ModIdentity mod = ModIdentity.Current;
        lock (adding)
        {
            if (tests.TryGetValue(mod, out var there))
            {
                there.Add((name, test));
                return;
            }
            tests[mod] = [(name, test)];
        }
        string wanted = Config.Load(ModData.Combine("selftest.cfg")).Get("run");
        if (!wanted.Split(',').Any(w => w.Trim() == mod.Id || w.Trim() == "all")) return;
        Log.Info("self-test: wanted, it starts when the player is in the game");
        GameTask.Run(() => RunAll(mod));
    }

    // One mod at a time: their tests could be in each other's way.
    static bool busy;

    static async GameTask RunAll(ModIdentity mod)
    {
        // The hub is still putting its things in place at first.
        await GameTask.Seconds(5);
        await GameTask.Until(() => !busy);
        busy = true;
        var report = new Report(mod);
        try
        {
            (string Name, Func<SelfTestRun, GameTask> Test)[] all;
            lock (adding) all = [.. tests[mod]];
            foreach ((string name, Func<SelfTestRun, GameTask> test) in all) await RunOne(report, name, test);
        }
        finally
        {
            busy = false;
            report.Close();
        }
    }

    static async GameTask RunOne(Report report, string name, Func<SelfTestRun, GameTask> test)
    {
        report.Write($"test: {name}");
        var t = new SelfTestRun(report);
        Exception? why = null;
        GameTaskRun run = GameTask.Run(async () =>
        {
            try
            {
                await test(t);
            }
            catch (Exception e)
            {
                why = e;
            }
        });
        if (!await GameTask.Until(() => run.IsDone, Patience))
        {
            run.Stop();
            t.Check($"it ends within {Patience:0} seconds", false);
        }
        else if (why != null)
        {
            t.Check($"it runs to its end ({why.GetType().Name}: {why.Message.Split('\n')[0]})", false);
            Log.Error($"self-test '{name}'", why);
        }
        t.CleanUp();
        if (t.Checks == 0) t.Check("it checks something", false);
    }

    internal sealed class Report
    {
        readonly ModIdentity _mod;
        readonly string _path;
        int _passed, _failed;

        public Report(ModIdentity mod)
        {
            _mod = mod;
            _path = ModData.Combine($"selftest-{mod.Id}.txt");
            File.WriteAllText(_path, $"{mod.Id}, H3Lib {H3LibInfo.Version}, game {H3LibInfo.Game}\n");
        }

        public void Write(string line)
        {
            Log.Info("self-test: " + line, _mod);
            File.AppendAllText(_path, line + "\n");
        }

        public void Count(string what, bool ok)
        {
            if (ok) _passed++;
            else _failed++;
            Write($"  {(ok ? "ok" : "FAILED")}: {what}");
        }

        // tools\self-test.ps1 waits for this line.
        public void Close() => Write($"{(_failed == 0 ? "PASS" : "FAIL")}: {_passed} passed, {_failed} failed");
    }
}

// What a self-test is given. Use it on Unity's thread, so not in GameTask.InBackground.
public sealed class SelfTestRun
{
    readonly SelfTest.Report _report;
    readonly List<Action> _after = [];

    internal SelfTestRun(SelfTest.Report report) => _report = report;

    internal int Checks { get; private set; }

    // what: what has to be so, in words you understand in a year. Gives ok back.
    public bool Check(string what, bool ok)
    {
        Checks++;
        _report.Count(what, ok);
        return ok;
    }

    // The report also has what it was.
    public bool Equal<T>(string what, T expected, T got) =>
        EqualityComparer<T>.Default.Equals(expected, got) ? Check($"{what}: {got}", true) : Check($"{what}: expected {expected}, got {got}", false);

    // For numbers that are never exactly the same twice, such as places and times.
    public bool Near(string what, float expected, float got, float within) =>
        Check($"{what}: {got:0.###}, expected {expected:0.###} give or take {within:0.###}", MathF.Abs(expected - got) <= within);

    // A line in the report.
    public void Note(string text) => _report.Write("  " + text);

    public GameTask Seconds(float seconds) => GameTask.Seconds(seconds);

    // Waits until it is so and checks that it became so in time.
    public async GameTask<bool> Until(string what, Func<bool> condition, float orSeconds = 5) => Check(what, await GameTask.Until(condition, orSeconds));

    // An item in front of the player, by its name or part of it. It is gone after the test.
    public GameObject Spawn(string item)
    {
        ItemDef def = GameItems.Find(item) ?? throw new ArgumentException($"the game has no item '{item}'");
        GameObject made = GameItems.SpawnInFront(def) ?? throw new InvalidOperationException($"'{item}' can't be spawned here");
        var keep = new GcHandle(made);
        After(() =>
        {
            if (Ui.IsAlive(keep)) Object.Destroy(new GameObject(keep.Target));
            keep.Dispose();
        });
        return made;
    }

    // Runs after this test, also when it failed: put settings back here.
    public void After(Action action) => _after.Add(action);

    // As if the player pressed it on the wrist menu. The menu needn't be open. On a number or choice it is the right one of its two
    // buttons.
    public void Press(WristItem item)
    {
        if (!item.Enabled) throw new InvalidOperationException($"'{item.Label}' is disabled");
        item.PressForTest();
    }

    // The left one: a number goes down, a choice goes back.
    public void PressLeft(WristStepper item)
    {
        if (!item.Enabled) throw new InvalidOperationException($"'{item.Label}' is disabled");
        item.StepForTest(-1);
    }

    internal void CleanUp()
    {
        for (int i = _after.Count - 1; i >= 0; i--)
        {
            try
            {
                _after[i]();
            }
            catch (Exception e)
            {
                Check($"cleaning up works ({e.Message.Split('\n')[0]})", false);
                Log.Error("cleaning up after a self-test", e);
            }
        }
    }
}
