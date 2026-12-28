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
// What they return has a Stop().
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
    static bool started;

    public static GameListener EveryFrame(Action action)
    {
        lock (adding) actions = [.. actions, action];
        Start();
        return new GameListener { Undo = () => { lock (adding) actions = Without(actions, action); } };
    }

    // For each new player object: when the game starts and usually after loading another scene. What you
    // listened to on the old one is gone, so this is the place to listen to a player's events. Don't call
    // the other GameLoop or Controls functions in it: those stay, and you would get one more each time.
    public static GameListener WhenPlayerAppears(Action<Player> action)
    {
        lock (adding) playerActions = [.. playerActions, action];
        Start();
        return new GameListener { Undo = () => { lock (adding) playerActions = Without(playerActions, action); } };
    }

    // With the scene the player is in now, also for the first one.
    public static GameListener WhenSceneChanges(Action<SceneDef> action)
    {
        lock (adding) sceneActions = [.. sceneActions, action];
        Start();
        return new GameListener { Undo = () => { lock (adding) sceneActions = Without(sceneActions, action); } };
    }

    // Without one of them, should it be there twice.
    internal static T[] Without<T>(T[] all, T one) where T : class
    {
        int at = Array.IndexOf(all, one);
        return at < 0 ? all : [.. all[..at], .. all[(at + 1)..]];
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
            if (started) return;
            if (MonoLayer.Active) Hook.After(Player.Methods.Update, (Player player) => Frame(player));
            else Il2Cpp.WithThread(() => Hook.Install(Player.Methods.Update,
                (delegate* unmanaged<nint, nint, void>)&UpdateHook, o => origUpdate = (delegate* unmanaged<nint, nint, void>)o));
            started = true;
        }
    }

    [UnmanagedCallersOnly]
    static void UpdateHook(nint self, nint method)
    {
        Original.Run(Player.Methods.Update, (nint)origUpdate, self);
        Frame(self);
    }

    static void Frame(nint self)
    {
        // Each on its own, so that trouble with one doesn't stop the others.
        if (sceneActions.Length > 0) Try("looking for a new scene", CheckScene);
        if (playerActions.Length > 0) CheckPlayer(self);
        if (timers.Length > 0) Try("in the timers", CheckTimers);
        foreach (Action action in actions)
        {
            if (!Try("in an every-frame function; it won't run again", action))
                lock (adding) actions = Without(actions, action);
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
    sealed class Seen(nint player)
    {
        public readonly GcHandle Player = GcHandle.Weak(player);
        public readonly HashSet<Action<Player>> Told = new();
        public Action<Player>[]? All;   // the functions there were when we last told them
    }

    static readonly List<Seen> players = new();

    static void CheckPlayer(nint self)
    {
        Seen? seen = null;
        foreach (Seen s in players)
            if (s.Player.Target == self) seen = s;
        if (seen == null)
        {
            foreach (Seen s in players)
                if (s.Player.Target == 0) s.Player.Dispose();
            players.RemoveAll(s => s.Player.Target == 0);
            players.Add(seen = new Seen(self));
        }
        Action<Player>[] all = playerActions;
        if (seen.All == all) return;
        seen.All = all;
        foreach (Action<Player> action in all)
            if (seen.Told.Add(action)) Try("when a player appeared", () => action(new Player(self)));
    }

    // --- scenes ------------------------------------------------------------------------------------

    static readonly HashSet<Action<SceneDef>> toldScene = new();
    static Scene scene;
    static int framesWithoutDef;
    static Action<SceneDef>[]? sceneTold;   // the functions there were when we last told them

    static void CheckScene()
    {
        Scene now = SceneManager.GetActiveScene();
        if (!MemoryMarshal.AsBytes(new ReadOnlySpan<Scene>(in now)).SequenceEqual(MemoryMarshal.AsBytes(new ReadOnlySpan<Scene>(in scene))))
        {
            scene = now;
            framesWithoutDef = 0;
            toldScene.Clear();
            sceneTold = null;
        }
        Action<SceneDef>[] all = sceneActions;
        if (sceneTold == all) return;
        if (framesWithoutDef > 600 && ++framesWithoutDef % 60 != 0) return;   // it won't come; look now and then
        // Unity's name for the scene is only the def's guid. The def can be set a little later.
        SceneDef? def = FLSceneManager._currentScene;
        if (def == null || def.Guid != now.name) def = SceneSettings.Current?.SceneDef;
        if (def == null || def.Guid != now.name)
        {
            if (++framesWithoutDef == 600) Log.Warn($"the game doesn't say which scene {now.name} is");
            return;
        }
        sceneTold = all;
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
