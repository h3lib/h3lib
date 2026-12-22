using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using H3Game.UnityEngine.SceneManagement;
using GameAwaitable = H3Game.UnityEngine.Awaitable;
using Time = H3Game.UnityEngine.Time;

namespace H3Lib;

// Waiting in the middle of a function, with async and await. What comes after an await runs on Unity's
// thread, so it may use the game.
//
//   static async GameTask Countdown()
//   {
//       for (int i = 3; i > 0; i--)
//       {
//           GameMessage.Show($"{i}", "");
//           await GameTask.Seconds(1);
//       }
//       await GameTask.Until(() => Controls.IsHeld(ControllerHand.Right, ControllerButton.Trigger));
//       string text = await GameTask.InBackground(() => File.ReadAllText(path));     // no game things in there
//       GameObject? gun = await GameTask.For<GameObject>(Items.SpawnItemAsync(ak));  // the game's own Awaitables
//   }
//
//   GameTask.Run(Countdown);                                    // from anywhere, OnLoad included
//   GameTaskRun r = GameTask.Run(Countdown, untilSceneChanges: true);   // the next await then ends it, and
//   r.Stop();                                                   // so does this. A finally in it still runs.
//
// Give your functions "async GameTask" or "async GameTask<int>", not "async void". An exception in one that
// nobody awaits is logged.
//
// Like GameLoop it needs a player to be there: while a scene loads, everything waits.
[AsyncMethodBuilder(typeof(GameTaskBuilder))]
public class GameTask
{
    internal readonly Task Inner;
    volatile bool _awaited;

    internal GameTask(Task inner)
    {
        Inner = inner;
        if (inner.IsCompletedSuccessfully) return;
        inner.ContinueWith(static (failed, me) =>
        {
            Exception why = failed.Exception!.InnerException!;
            // Whoever started it gets until the next frame to await it.
            Post(() => { if (!((GameTask)me!)._awaited) Log.Error("in a GameTask that nobody awaits", why); });
        }, this, default, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    // Finished, also when by an exception or by Stop.
    public bool IsDone => Inner.IsCompleted;

    public GameTaskAwaiter GetAwaiter() => new(Awaited());

    internal Task Awaited()
    {
        _awaited = true;
        Start();
        return Inner;
    }

    // --- waiting -----------------------------------------------------------------------------------

    // Game time, which stands still while the game is paused. With evenPaused, seconds of the clock.
    public static GameTask Seconds(float seconds, bool evenPaused = false)
    {
        if (evenPaused)
        {
            long end = Environment.TickCount64 + (long)(seconds * 1000);
            return Wait(() => Environment.TickCount64 >= end, Nothing);
        }
        float? due = OnUnityThread ? Time.time + seconds : null;
        return Wait(() => Time.time >= (due ??= Time.time + seconds), Nothing);
    }

    public static GameTask NextFrame() => Frames(1);

    public static GameTask Frames(int count)
    {
        int? due = OnUnityThread ? Time.frameCount + count : null;
        return Wait(() => Time.frameCount >= (due ??= Time.frameCount + count), Nothing);
    }

    // Asks every frame. Gives true, or false if it took longer than so many seconds of game time.
    public static GameTask<bool> Until(Func<bool> condition, float orSeconds = float.PositiveInfinity)
    {
        float? end = OnUnityThread ? Time.time + orSeconds : null;
        bool met = false;
        return Wait(() => (met = condition()) || Time.time >= (end ??= Time.time + orSeconds), () => met);
    }

    // Does slow work, such as reading a big file, without holding up the game. The work must not touch the
    // game or Unity in any way; do that with what it returns.
    public static GameTask InBackground(Action work) => After(Task.Run(work));
    public static GameTask<T> InBackground<T>(Func<T> work)
    {
        Task<T> task = Task.Run(work);
        return Wait(() => task.IsCompleted, () => task.GetAwaiter().GetResult());
    }

    static GameTask After(Task task) => Wait(() => task.IsCompleted, () => { task.GetAwaiter().GetResult(); return true; });

    public static GameTask All(params GameTask[] tasks) => After(Task.WhenAll(Array.ConvertAll(tasks, t => t.Awaited())));

    // Something the game itself does in its own time: what its functions that return an Awaitable (a wrapper,
    // or an nint for those with a result) gave you. Only once for each, and only for one that you started: the
    // game uses the object again afterwards. An exception in there comes out here. Stop doesn't stop the game's work.
    public static GameTask For(nint awaitable) => Wait(awaitable, false, _ => true);
    public static GameTask<T?> For<T>(nint awaitable) where T : class, IWrapper<T> => Wait(awaitable, true, T.From);

    // The same for a number, a bool or a struct.
    public static unsafe GameTask<T> ForValue<T>(nint awaitable) where T : unmanaged => Wait(awaitable, true, boxed => Il2Cpp.Unbox<T>(boxed));

    // As Unity itself does for one in a coroutine: ask IsCompleted every frame, then get the result, once.
    static GameTask<T> Wait<T>(nint awaitable, bool needsResult, Func<nint, T> result)
    {
        if (awaitable == 0) throw new ArgumentException("the game gave no Awaitable to wait for");
        Il2CppClass type = Il2Cpp.ClassOf(awaitable);
        bool hasResult = type.Name == "Awaitable`1";
        if (!hasResult && type.Name != "Awaitable") throw new ArgumentException($"{type} is not an Awaitable");
        if (needsResult && !hasResult) throw new ArgumentException("this Awaitable has no result; use GameTask.For(...)");
        var keep = new GcHandle(awaitable);
        nint plain = hasResult ? type.Field("_awaitable").GetObject(awaitable) : awaitable;
        return Wait(() => new GameAwaitable(plain).IsCompleted, () =>
        {
            if (!hasResult) new GameAwaitable(plain).PropagateExceptionAndRelease();
            return result(hasResult ? type.Method("GetResult").Invoke(awaitable) : 0);
        }, keep.Dispose);
    }

    // --- running -----------------------------------------------------------------------------------

    static readonly AsyncLocal<CancellationToken> stop = new();
    static readonly List<(CancellationTokenSource Stop, Scene Scene)> sceneRuns = new();   // Unity's thread only

    // For other things that can be cancelled, inside a function given to Run: Task.Delay(100, GameTask.StopToken).
    public static CancellationToken StopToken => stop.Value;

    // Starts it at once, or in the next frame when this isn't Unity's thread.
    public static GameTaskRun Run(Func<GameTask> function, bool untilSceneChanges = false)
    {
        var source = new CancellationTokenSource();
        return new GameTaskRun(RunAsync(function, untilSceneChanges, source).Awaited(), source);
    }

    static async GameTask RunAsync(Func<GameTask> function, bool untilSceneChanges, CancellationTokenSource source)
    {
        stop.Value = source.Token;   // for this function and those it calls
        try
        {
            if (!OnUnityThread) await Frames(0);
            if (untilSceneChanges) sceneRuns.Add((source, SceneManager.GetActiveScene()));
            await function();
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        finally
        {
            if (untilSceneChanges) sceneRuns.RemoveAll(r => r.Stop == source);
        }
    }

    internal static bool SameScene(Scene a, Scene b) => MemoryMarshal.AsBytes(new ReadOnlySpan<Scene>(in a))
        .SequenceEqual(MemoryMarshal.AsBytes(new ReadOnlySpan<Scene>(in b)));

    // --- every frame -------------------------------------------------------------------------------

    static readonly Func<bool> Nothing = () => true;
    static readonly object adding = new();
    static readonly Context context = new();
    static List<Action> posted = new(), running = new();
    static List<Func<bool>> waiting = new(), asking = new();   // each says whether it is over
    static bool started;
    static volatile int unityThread = -1;

    static bool OnUnityThread => Environment.CurrentManagedThreadId == unityThread;

    static GameTask<T> Wait<T>(Func<bool> done, Func<T> result, Action? cleanUp = null)
    {
        var source = new TaskCompletionSource<T>();
        CancellationToken stopped = stop.Value;
        bool Over()
        {
            if (stopped.IsCancellationRequested)
            {
                cleanUp?.Invoke();
                source.TrySetCanceled(stopped);
                return true;
            }
            T value;
            try
            {
                if (!done()) return false;
                value = result();
            }
            catch (Exception e)
            {
                cleanUp?.Invoke();
                source.TrySetException(e);
                return true;
            }
            cleanUp?.Invoke();
            source.TrySetResult(value);   // runs what comes after the await
            return true;
        }
        lock (adding) waiting.Add(Over);
        Start();
        return new GameTask<T>(source.Task);
    }

    static void Post(Action action)
    {
        lock (adding) posted.Add(action);
        Start();
    }

    // Any use of GameTask does this. After it, "async void" functions that begin on Unity's thread are safe too.
    public static void Start()
    {
        lock (adding)
        {
            if (started) return;
            started = true;
        }
        GameLoop.EveryFrame(Frame);
    }

    static void Frame()
    {
        unityThread = Environment.CurrentManagedThreadId;
        if (SynchronizationContext.Current != context) SynchronizationContext.SetSynchronizationContext(context);

        if (sceneRuns.Count > 0)
        {
            Scene now = SceneManager.GetActiveScene();
            var over = sceneRuns.FindAll(r => !SameScene(r.Scene, now));
            sceneRuns.RemoveAll(over.Contains);
            foreach (var run in over) Try(run.Stop.Cancel);
        }

        // What is added from here on is for the next frame.
        lock (adding)
        {
            (posted, running) = (running, posted);
            (waiting, asking) = (asking, waiting);
        }
        foreach (Action action in running) Try(action);
        running.Clear();
        foreach (Func<bool> over in asking)
        {
            bool done = true;
            Try(() => done = over());
            if (!done) lock (adding) waiting.Add(over);
        }
        asking.Clear();
    }

    static void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Log.Error("after an await", e);
        }
    }

    // What .NET's own await uses to get back to where it began: also "await httpClient.GetAsync(...)" in an
    // async GameTask, or in an async void on Unity's thread, goes on in the game.
    sealed class Context : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => GameTask.Post(() => d(state));

        public override void Send(SendOrPostCallback d, object? state)
        {
            if (OnUnityThread) d(state);
            else throw new NotSupportedException("GameTask: waiting for Unity's thread from another could hang the game");
        }

        public override SynchronizationContext CreateCopy() => this;
    }

    internal static void UseContext() => SynchronizationContext.SetSynchronizationContext(context);

    internal static bool CanGoOn(Task task) => task.IsCompleted && OnUnityThread;

    internal static void CheckDone(Task task)
    {
        if (!task.IsCompleted) throw new InvalidOperationException("GameTask: use await; waiting for it here would hang the game");
    }
}

// The same, with a result.
[AsyncMethodBuilder(typeof(GameTaskBuilder<>))]
public sealed class GameTask<T> : GameTask
{
    internal GameTask(Task<T> inner) : base(inner) { }

    public new GameTaskAwaiter<T> GetAwaiter() => new((Task<T>)Awaited());
}

// From GameTask.Run.
public sealed class GameTaskRun : GameTask
{
    readonly CancellationTokenSource _stop;

    internal GameTaskRun(Task inner, CancellationTokenSource stop) : base(inner) => _stop = stop;

    // Ends it where it awaits something of GameTask's, in the next frame.
    public void Stop() => _stop.Cancel();
}

// --- what the compiler uses for await and async ------------------------------------------------------

public readonly struct GameTaskAwaiter : ICriticalNotifyCompletion
{
    readonly Task _task;
    internal GameTaskAwaiter(Task task) => _task = task;

    public bool IsCompleted => GameTask.CanGoOn(_task);

    public void GetResult()
    {
        GameTask.CheckDone(_task);
        _task.GetAwaiter().GetResult();
    }

    public void OnCompleted(Action continuation)
    {
        SynchronizationContext? before = SynchronizationContext.Current;
        GameTask.UseContext();   // it goes on where this says
        try
        {
            _task.GetAwaiter().OnCompleted(continuation);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }

    public void UnsafeOnCompleted(Action continuation)
    {
        SynchronizationContext? before = SynchronizationContext.Current;
        GameTask.UseContext();   // it goes on where this says
        try
        {
            _task.GetAwaiter().UnsafeOnCompleted(continuation);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }
}

public readonly struct GameTaskAwaiter<T> : ICriticalNotifyCompletion
{
    readonly Task<T> _task;
    internal GameTaskAwaiter(Task<T> task) => _task = task;

    public bool IsCompleted => GameTask.CanGoOn(_task);

    public T GetResult()
    {
        GameTask.CheckDone(_task);
        return _task.GetAwaiter().GetResult();
    }

    public void OnCompleted(Action continuation) => new GameTaskAwaiter(_task).OnCompleted(continuation);
    public void UnsafeOnCompleted(Action continuation) => new GameTaskAwaiter(_task).UnsafeOnCompleted(continuation);
}

// .NET's own builder, started with the way back to Unity's thread in place.
public struct GameTaskBuilder
{
    AsyncTaskMethodBuilder _inner;

    public static GameTaskBuilder Create() => new() { _inner = AsyncTaskMethodBuilder.Create() };

    public GameTask Task => new(_inner.Task);

    public void Start<M>(ref M machine) where M : IAsyncStateMachine
    {
        SynchronizationContext? before = SynchronizationContext.Current;
        GameTask.UseContext();
        try
        {
            _inner.Start(ref machine);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }

    public void SetStateMachine(IAsyncStateMachine machine) => _inner.SetStateMachine(machine);
    public void SetResult() => _inner.SetResult();
    public void SetException(Exception e) => _inner.SetException(e);
    public void AwaitOnCompleted<A, M>(ref A awaiter, ref M machine) where A : INotifyCompletion where M : IAsyncStateMachine =>
        _inner.AwaitOnCompleted(ref awaiter, ref machine);
    public void AwaitUnsafeOnCompleted<A, M>(ref A awaiter, ref M machine) where A : ICriticalNotifyCompletion where M : IAsyncStateMachine =>
        _inner.AwaitUnsafeOnCompleted(ref awaiter, ref machine);
}

public struct GameTaskBuilder<T>
{
    AsyncTaskMethodBuilder<T> _inner;

    public static GameTaskBuilder<T> Create() => new() { _inner = AsyncTaskMethodBuilder<T>.Create() };

    public GameTask<T> Task => new(_inner.Task);

    public void Start<M>(ref M machine) where M : IAsyncStateMachine
    {
        SynchronizationContext? before = SynchronizationContext.Current;
        GameTask.UseContext();
        try
        {
            _inner.Start(ref machine);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }

    public void SetStateMachine(IAsyncStateMachine machine) => _inner.SetStateMachine(machine);
    public void SetResult(T result) => _inner.SetResult(result);
    public void SetException(Exception e) => _inner.SetException(e);
    public void AwaitOnCompleted<A, M>(ref A awaiter, ref M machine) where A : INotifyCompletion where M : IAsyncStateMachine =>
        _inner.AwaitOnCompleted(ref awaiter, ref machine);
    public void AwaitUnsafeOnCompleted<A, M>(ref A awaiter, ref M machine) where A : ICriticalNotifyCompletion where M : IAsyncStateMachine =>
        _inner.AwaitUnsafeOnCompleted(ref awaiter, ref machine);
}
