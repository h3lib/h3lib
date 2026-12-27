using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using H3Lib;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// GameTask: waiting, other threads, the game's own Awaitables, stopping, exceptions. The log must have
// "on purpose" three times from here: a lonely GameTask, one from Run, and an async void.
static class Tasks
{
    static readonly List<string> early = [];
    static int unity;

    static bool OnUnity => Environment.CurrentManagedThreadId == unity;

    public static void Listen()
    {
        int loader = Environment.CurrentManagedThreadId;
        GameTask.Run(async () =>
        {
            unity = Environment.CurrentManagedThreadId;
            // The Mod Manager's loader has a thread of its own; Holster's loads mods on Unity's. Both are fine.
            Log.Info($"mods were loaded on {(unity == loader ? "Unity's thread" : "another thread")}");
            early.Add("ran");
            await GameTask.Seconds(0.1f);
            early.Add($"player: {Player.I != null}");
        });
        early.Add("loaded");
    }

    public static void Run(Action<string, bool> check)
    {
        check($"started while loading: {string.Join(", ", early)}", early.SequenceEqual(["loaded", "ran", "player: True"]));
        check("the test runs on Unity's thread", OnUnity);
        GameTask.Run(() => Waits(check));
        GameTask.Run(() => Awaitables(check));
        GameTask.Run(() => Stops(check));
        _ = Lonely();
        GameTask.Run(Lonely);
        LonelyVoid();
    }

    static async GameTask Waits(Action<string, bool> check)
    {
        int frame = UnityEngine.Time.frameCount;
        await GameTask.NextFrame();
        check($"the next frame: {UnityEngine.Time.frameCount - frame} later", UnityEngine.Time.frameCount == frame + 1 && OnUnity);
        float time = UnityEngine.Time.time;
        await GameTask.Seconds(0.5f);
        time = UnityEngine.Time.time - time;
        check($"waited 0.5 s: {time:0.000}", time >= 0.499f && time < 0.7f);

        int asked = 0;
        check("until something is so", await GameTask.Until(() => ++asked == 5, 5) && asked == 5);
        check("until time runs out", !await GameTask.Until(() => false, 0.2f));

        int thread = await GameTask.InBackground(() =>
        {
            Thread.Sleep(50);
            return Environment.CurrentManagedThreadId;
        });
        check($"in the background: thread {thread}, then {Environment.CurrentManagedThreadId}", thread != unity && OnUnity);
        await Task.Delay(50);
        check(".NET's own Task comes back too", OnUnity && Player.I!.Head != null);

        string caught = "";
        try
        {
            await GameTask.InBackground(() => throw new InvalidOperationException("from the background"));
        }
        catch (InvalidOperationException e)
        {
            caught = e.Message;
        }
        check($"caught '{caught}'", caught == "from the background" && OnUnity);
        await GameTask.All(GameTask.Seconds(0.1f), GameTask.InBackground(() => { }), Twice(4));
        check($"a result: {await Twice(4)}", await Twice(4) == 8 && OnUnity);
    }

    static async GameTask<int> Twice(int n)
    {
        await GameTask.NextFrame();
        return n * 2;
    }

    static async GameTask Awaitables(Action<string, bool> check)
    {
        // One with a result, which has to be loaded first, and the same again, which may be there at once.
        ItemDef ak = GameItems.Find("AK74")!;
        for (int i = 0; i < 2; i++)
        {
            int frame = UnityEngine.Time.frameCount;
            nint made = Items.SpawnItemAsync(ak);
            Log.Info($"{Il2Cpp.ClassOf(made)}");
            UnityEngine.GameObject? gun = await GameTask.For<UnityEngine.GameObject>(made);
            check($"SpawnItemAsync gave {gun?.name} after {UnityEngine.Time.frameCount - frame} frames", gun != null && GameItems.Of(gun) == ak && OnUnity);
            if (gun != null) UnityEngine.Object.Destroy(gun);
        }

        // One without: a few taps in the hand.
        float time = UnityEngine.Time.time;
        await GameTask.For(Player.I!.RightInteractionHand!.PlayHapticTaps(0.2f, 3, 0.1f));
        check($"PlayHapticTaps took {UnityEngine.Time.time - time:0.00} s", OnUnity);

        bool refused = false;
        try
        {
            await GameTask.For(ak);
        }
        catch (ArgumentException)
        {
            refused = true;
        }
        check("an item is not an Awaitable", refused);
    }

    static async GameTask Stops(Action<string, bool> check)
    {
        var heard = new List<string>();
        GameTaskRun run = GameTask.Run(async () =>
        {
            try
            {
                heard.Add("started");
                while (true) await Inner();
            }
            finally
            {
                heard.Add($"ended {OnUnity}");
            }
        }, untilSceneChanges: true);
        check("starts at once", heard.Count == 1);
        await GameTask.Seconds(0.3f);
        check("still going in the same scene", !run.IsDone);
        run.Stop();
        await GameTask.Frames(2);
        check($"stopped: {string.Join(", ", heard)}", run.IsDone && heard.SequenceEqual(["started", "ended True"]));
    }

    static async GameTask Inner() => await GameTask.NextFrame();

    static async GameTask Lonely()
    {
        await GameTask.NextFrame();
        throw new InvalidOperationException("on purpose, nobody awaits");
    }

    static async void LonelyVoid()
    {
        await GameTask.NextFrame();
        throw new InvalidOperationException("on purpose, async void");
    }
}
