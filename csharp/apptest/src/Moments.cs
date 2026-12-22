using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using Footlong = H3Game.Footlong;
using Time = H3Game.UnityEngine.Time;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// GameLoop's timers, players and scenes, asked for while loading, before there is a player.
static class Moments
{
    static readonly List<string> scenes = [];
    static readonly List<nint> players = [];
    static readonly List<float> ticks = [];
    static float ranAt = -1, afterAt = -1;
    static int thrown, stopped;

    public static void Listen()
    {
        GameLoop.WhenSceneChanges(s => { scenes.Add(s.Guid!); Log.Info($"scene {s.Name}, {s.name}, {s.RefId.RefId}, game mode {s.GameMode?.name}"); });
        GameLoop.WhenPlayerAppears(p => { players.Add(p); Log.Info($"player {p.name} in {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}"); });
        GameLoop.WhenPlayerAppears(_ => throw new InvalidOperationException("on purpose, for a player"));
        GameLoop.Run(() => ranAt = Time.time);
        GameLoop.After(2, () => afterAt = Time.time);
        GameTimer? every = null;
        every = GameLoop.Every(0.5f, () =>
        {
            ticks.Add(Time.time);
            if (ticks.Count == 4) every!.Stop();
        });
        GameLoop.Every(0.1f, () => { thrown++; throw new InvalidOperationException("on purpose, in a timer"); });
        GameLoop.After(1, () => stopped++).Stop();
    }

    public static void Run(Action<string, bool> check)
    {
        nint now = UnityEngine.Object.FindObjectsOfType(Footlong.Player.GameClass.TypeObject, false)![0]!;
        string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name!;
        check($"scenes: {scenes.Count}", scenes.Count > 0 && scenes.Last() == scene);
        check($"players: {players.Count}", players.Count > 0 && players.Last() == now && players.Count <= scenes.Count);
        check($"next frame at {ranAt:0.00}, 2 seconds later at {afterAt:0.00}", ranAt >= 0 && afterAt - ranAt is >= 2 and < 2.5f);
        check($"every half second, 4 times: {string.Join(", ", ticks.Select(t => t.ToString("0.00")))}",
            ticks.Count == 4 && ticks.Zip(ticks.Skip(1)).All(p => p.Second - p.First is >= 0.5f and < 1));
        check($"a failing timer ran {thrown} time, a stopped one {stopped}", thrown == 1 && stopped == 0);
        bool late = false, lateScene = false;
        GameLoop.WhenPlayerAppears(_ => late = true);
        GameLoop.WhenSceneChanges(_ => lateScene = true);
        check("not before the next frame", !late && !lateScene);
        Log.Info($"frame {Time.frameCount}");
        GameLoop.After(0.2f, () => Log.Info(late && lateScene ? "a late one is told about the player and scene too" : "FAILED: a late one is told about the player and scene too"));
    }
}
