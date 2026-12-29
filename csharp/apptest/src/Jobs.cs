using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using H3Lib;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// GameJob and SelfTest.
static class Jobs
{
    public static void Run(Action<string, bool> check) => GameTask.Run(async () =>
    {
        try
        {
            await Work(check);
            await Tests(check);
        }
        catch (Exception e)
        {
            Log.Error("jobs test", e);
            check("jobs test ran to the end", false);
        }
    });

    static async GameTask Work(Action<string, bool> check)
    {
        int unity = Environment.CurrentManagedThreadId, there = unity, after = 0, frame = UnityEngine.Time.frameCount;
        GameJob job = GameJob.Start("Counting", j =>
        {
            there = Environment.CurrentManagedThreadId;
            for (int i = 0; i < 10; i++)
            {
                j.Report(i / 10f, "numbers");
                Thread.Sleep(50);
            }
        }, () => after = Environment.CurrentManagedThreadId);
        await GameTask.Until(() => job.Progress >= 0.3f, 5);
        check($"while it works: {job.Status}", job.State == GameJobState.Running && job.Status.StartsWith("Counting: numbers, ") && after == 0);
        await GameTask.Until(() => job.IsDone, 5);
        frame = UnityEngine.Time.frameCount - frame;
        check($"the game went on for {frame} frames, on another thread: {there != unity}", frame > 5 && there != unity);
        check($"and after it on Unity's: {job.Status}", after == unity && job.State == GameJobState.Done && job.Status == "Counting: done" && job.Progress == 1);

        Exception? why = null;
        bool ran = false;
        GameJob fails = GameJob.Start("Failing", _ => throw new IOException("on purpose, in a job"), () => ran = true, e => why = e);
        await GameTask.Until(() => fails.IsDone, 5);
        check($"one that fails: {fails.Status}", why is IOException && !ran && fails.Status == "Failing: failed, on purpose, in a job");

        GameJob stopped = GameJob.Start("Forever", j => { while (true) { j.Report(0); Thread.Sleep(10); } }, () => ran = true, _ => ran = true);
        await GameTask.Seconds(0.2f);
        stopped.Stop();
        await GameTask.Until(() => stopped.IsDone, 5);
        check($"stopped: {stopped.Status}", stopped.State == GameJobState.Stopped && !ran);

        // Once: made, found again, made again for a new version, and nothing left of one that fails.
        string own = ModData.Combine("apptest"), made = "";
        if (Directory.Exists(own)) Directory.Delete(own, true);
        int times = 0;
        async GameTask<string> Once(int version, bool fail = false)
        {
            made = "";
            GameJob once = GameJob.Once("Once", "test", version, (_, folder) =>
            {
                times++;
                Directory.CreateDirectory(folder + "/in");
                File.WriteAllText(folder + "/in/a.txt", $"version {version}");
                if (fail) throw new IOException("on purpose, halfway");
            }, folder => made = File.ReadAllText(folder + "/in/a.txt"));
            await GameTask.Until(() => once.IsDone, 5);
            return $"{once.State} {made} {times}";
        }
        string[] outcomes = [await Once(1), await Once(1), await Once(2), await Once(3, fail: true), await Once(2)];
        check($"once: {string.Join(", ", outcomes)}", outcomes.SequenceEqual(["Done version 1 1", "Done version 1 1", "Done version 2 2", "Failed  3", "Done version 2 3"]));
        Directory.Delete(own, true);
    }

    static async GameTask Tests(Action<string, bool> check)
    {
        string request = ModData.Combine("selftest.cfg"), report = ModData.Combine("selftest-apptest.txt");
        File.WriteAllText(request, "run=other, apptest\n");
        int cleaned = 0;
        UnityEngine.GameObject? gun = null;
        SelfTest.Add("passes", async t =>
        {
            t.After(() => cleaned++);
            gun = t.Spawn("AK-74");
            await t.Until("the gun is awake", () => gun.activeInHierarchy);
            t.Equal("sum", 4, 2 + 2);
            t.Near("pi", 3.14f, MathF.PI, 0.01f);
        });
        SelfTest.Add("fails", t =>
        {
            t.After(() => cleaned++);
            t.Equal("this fails on purpose", 1, 2);
        });
        SelfTest.Add("throws", _ => throw new InvalidOperationException("on purpose, in a self-test"));
        SelfTest.Add("empty", _ => { });
        File.Delete(request);
        await GameTask.Until(() => File.Exists(report) && File.ReadAllText(report).Contains("passed,"), 15);
        string[] lines = File.ReadAllLines(report);
        foreach (string line in lines) Log.Info("report | " + line);
        check($"self-tests: {lines[^1]}", lines[^1] == "FAIL: 3 passed, 3 failed");
        check($"cleaned up {cleaned} times", cleaned == 2);
        check("in order", string.Join(" ", lines.Where(l => l.StartsWith("test: ")).Select(l => l[6..])) == "passes fails throws empty");
        await GameTask.Seconds(0.2f);
        check("the gun is gone", !UnityEngine.Object.IsNativeObjectAlive(gun!));
        File.Delete(report);
    }
}
