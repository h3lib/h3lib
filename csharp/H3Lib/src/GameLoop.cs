using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using H3Game.UnityEngine.SceneManagement;

namespace H3Lib;

// Runs your code on Unity's thread at the right moment. Call these from anywhere, OnLoad included.
//
//   GameLoop.EveryFrame(() => ...);
//   GameLoop.WhenPlayerAppears(player => player.ListenOnTakeDamage(...));
//   GameLoop.WhenSceneChanges(scene => Log.Info(scene.Name!));
//   GameTimer t = GameLoop.Every(5, () => ...);   // seconds; After(5, ...) does it once
//   GameLoop.Run(() => ...);                      // once, in the next frame
//
// All of it needs a player to be there, as there is in every scene you can stand in. An exception is
// logged; a function that runs again and again is stopped by it, so it can't fill the log.
public static unsafe class GameLoop
{
    static readonly object adding = new();
    // Replaced, never changed: a mod may add while the game's thread goes through them.
    static volatile Action[] actions = [];
    static volatile Action<Player>[] playerActions = [];
    static volatile Action<SceneDef>[] sceneActions = [];
    static volatile GameTimer[] timers = [];
    static delegate* unmanaged<nint, nint, void> origUpdate;

    public static void EveryFrame(Action action)
    {
        lock (adding) actions = [.. actions, action];
        Start();
    }

    // For each new player object: when the game starts and usually after loading another scene. What you
    // listened to on the old one is gone, so this is the place to listen to a player's events.
    public static void WhenPlayerAppears(Action<Player> action)
    {
        lock (adding) playerActions = [.. playerActions, action];
        Start();
    }

    // With the scene the player is in now, also for the first one.
    public static void WhenSceneChanges(Action<SceneDef> action)
    {
        lock (adding) sceneActions = [.. sceneActions, action];
        Start();
    }

    // Seconds of game time: it stands still while the game is paused. Counts from the next frame.
    public static GameTimer After(float seconds, Action action) => AddTimer(new GameTimer(seconds, false, action));
    public static GameTimer Every(float seconds, Action action) => AddTimer(new GameTimer(seconds, true, action));
    public static GameTimer Run(Action action) => After(0, action);

    static GameTimer AddTimer(GameTimer timer)
    {
        lock (adding) timers = [.. timers, timer];
        Start();
        return timer;
    }

    internal static void Remove(GameTimer timer)
    {
        lock (adding) timers = Array.FindAll(timers, t => t != timer);
    }

    static void Start()
    {
        lock (adding)
        {
            if (origUpdate == null)
                Hook.Install(Player.Methods.Update,
                    (delegate* unmanaged<nint, nint, void>)&UpdateHook, o => origUpdate = (delegate* unmanaged<nint, nint, void>)o);
        }
    }

    [UnmanagedCallersOnly]
    static void UpdateHook(nint self, nint method)
    {
        origUpdate(self, method);
        try
        {
            if (sceneActions.Length > 0) CheckScene();
            if (playerActions.Length > 0) CheckPlayer(self);
            if (timers.Length > 0) CheckTimers();
        }
        catch (Exception e)
        {
            Log.Error("GameLoop", e);
        }
        foreach (Action action in actions)
        {
            if (!Try("in an every-frame function; it won't run again", action))
                lock (adding) actions = Array.FindAll(actions, a => a != action);
        }
    }

    static bool Try(string where, Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e)
        {
            Log.Error(where, e);
            return false;
        }
    }

    // --- players -----------------------------------------------------------------------------------

    // The ones we have seen, and which functions know them. Weak: an address can be used again later.
    static readonly List<(GcHandle Player, HashSet<Action<Player>> Told)> players = new();

    static void CheckPlayer(nint self)
    {
        HashSet<Action<Player>>? told = null;
        foreach ((GcHandle known, HashSet<Action<Player>> t) in players)
            if (known.Target == self) told = t;
        if (told == null)
        {
            foreach ((GcHandle known, _) in players)
                if (known.Target == 0) known.Dispose();
            players.RemoveAll(p => p.Player.Target == 0);
            players.Add((GcHandle.Weak(self), told = new()));
        }
        Action<Player>[] all = playerActions;
        if (told.Count == all.Length) return;
        foreach (Action<Player> action in all)
            if (told.Add(action)) Try("when a player appeared", () => action(new Player(self)));
    }

    // --- scenes ------------------------------------------------------------------------------------

    static readonly HashSet<Action<SceneDef>> toldScene = new();
    static Scene scene;
    static int framesWithoutDef;

    static void CheckScene()
    {
        Scene now = SceneManager.GetActiveScene();
        if (!MemoryMarshal.AsBytes(new ReadOnlySpan<Scene>(in now)).SequenceEqual(MemoryMarshal.AsBytes(new ReadOnlySpan<Scene>(in scene))))
        {
            scene = now;
            framesWithoutDef = 0;
            toldScene.Clear();
        }
        Action<SceneDef>[] all = sceneActions;
        if (toldScene.Count == all.Length) return;
        // Unity's name for the scene is only the def's guid. The def can be set a little later.
        SceneDef? def = FLSceneManager._currentScene;
        if (def == null || def.Guid != now.name) def = SceneSettings.Current?.SceneDef;
        if (def == null || def.Guid != now.name)
        {
            if (++framesWithoutDef == 600) Log.Warn($"the game doesn't say which scene {now.name} is");
            return;
        }
        foreach (Action<SceneDef> action in all)
            if (toldScene.Add(action)) Try("when the scene changed", () => action(def));
    }

    // --- timers ------------------------------------------------------------------------------------

    static void CheckTimers()
    {
        float now = H3Game.UnityEngine.Time.time;
        foreach (GameTimer timer in timers)
        {
            timer.Due ??= now + timer.Seconds;
            if (now < timer.Due || timer.Stopped) continue;
            if (timer.Repeats) timer.Due = now + timer.Seconds;
            else timer.Stop();
            if (!Try("in a timer", timer.Action)) timer.Stop();
        }
    }
}

// From GameLoop.After, Every and Run.
public sealed class GameTimer
{
    internal readonly float Seconds;
    internal readonly bool Repeats;
    internal readonly Action Action;
    internal float? Due;
    internal volatile bool Stopped;

    internal GameTimer(float seconds, bool repeats, Action action)
    {
        Seconds = seconds;
        Repeats = repeats;
        Action = action;
    }

    public void Stop()
    {
        Stopped = true;
        GameLoop.Remove(this);
    }
}
