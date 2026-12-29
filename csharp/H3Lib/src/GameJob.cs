using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace H3Lib;

// Long work beside the game, such as reading or converting many files. The game goes on meanwhile, and you can show how far
// it is:
//
//   GameJob job = GameJob.Start("Counting words", job =>
//   {
//       for (int i = 0; i < files.Length; i++)
//       {
//           job.Report((float)i / files.Length, Path.GetFileName(files[i]));
//           words += File.ReadAllText(files[i]).Split(' ').Length;
//       }
//   }, () => GameMessage.Show("Done", $"{words} words."));
//
//   page.Text(() => job.Status);     // on a WristPage or in ModPages: "Counting words: notes.txt, 42%"
//
// The work must not touch the game or Unity in any way, and not Config.Shared either. What comes after it (onDone, onFailed)
// runs on Unity's thread and may. For short waits in the middle of a function there is GameTask. New in 0.17.
public sealed class GameJob
{
    static readonly HashSet<string> folders = [];

    readonly ModIdentity mod = ModIdentity.Current;
    volatile string step = "", error = "";
    volatile float progress;
    volatile bool stop;
    volatile int state;
    long logged = -100_000;
    string loggedStep = "";

    GameJob(string name) => Name = name;

    public string Name { get; }
    public GameJobState State => (GameJobState)state;
    public bool IsDone => State != GameJobState.Running;

    // From 0 to 1, as the work last said, and what it was busy with.
    public float Progress => progress;
    public string Step => step;

    // What went wrong; empty if nothing did.
    public string Error => error;

    // One line for the player: "Reading the maps: textures, 42%".
    public string Status => State switch
    {
        GameJobState.Running => $"{Name}: {(Step == "" ? "" : Step + ", ")}{MathF.Floor(Progress * 100):0}%",
        GameJobState.Done => $"{Name}: done",
        GameJobState.Stopped => $"{Name}: stopped",
        _ => $"{Name}: failed, {Error}",
    };

    // onFailed gets the exception. It is in the log too.
    public static GameJob Start(string name, Action<GameJob> work, Action? onDone = null, Action<Exception>? onFailed = null)
    {
        var job = new GameJob(name);
        job.Begin(() => work(job), onDone, onFailed);
        return job;
    }

    // Work to do only once, not every time the game starts. It puts its files in the folder it gets, and onDone gets the folder
    // they are in: at once if they were made before. Raise version when the work makes something else than it used to, and it is
    // done again.
    //
    //   GameJob.Once("Making thumbnails", "thumbnails", 1,
    //       (job, folder) => File.WriteAllText(folder + "/a.txt", "..."),
    //       folder => Log.Info(File.ReadAllText(folder + "/a.txt")));
    //
    // The files are in <ModData>/<mod id>/cache/<cache>. If the game stops halfway nothing is kept and the next start does it
    // again, so what onDone finds is always whole. Work that failed is tried again at the next start too.
    public static GameJob Once(string name, string cache, int version, Action<GameJob, string> work, Action<string>? onDone = null, Action<Exception>? onFailed = null)
    {
        if (cache == "" || !cache.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) throw new ArgumentException($"cache may have letters, digits, - and _: '{cache}'");
        var job = new GameJob(name);
        string folder = ModData.Combine($"{job.mod.Id}/cache/{cache}"), part = folder + ".part", mark = folder + "/.version";
        lock (folders)
            if (!folders.Add(folder)) throw new InvalidOperationException($"another job is using the cache '{cache}'");
        job.Begin(() =>
        {
            try
            {
                if (File.Exists(mark) && File.ReadAllText(mark) == $"{version}") return;
                if (Directory.Exists(part)) Directory.Delete(part, true);
                Directory.CreateDirectory(part);
                work(job, part);
                File.WriteAllText(part + "/.version", $"{version}");
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
                Directory.Move(part, folder);
            }
            finally
            {
                lock (folders) folders.Remove(folder);
            }
        }, () => onDone?.Invoke(folder), onFailed);
        return job;
    }

    // Call this in the work, as often as you like: the log gets a line every few seconds at most. It is also where Stop ends the
    // work.
    public void Report(float progress, string step = "")
    {
        if (stop) throw new OperationCanceledException();
        this.progress = Math.Clamp(progress, 0, 1);
        this.step = step;
        long now = Environment.TickCount64;
        if (now - logged < (step == loggedStep ? 10_000 : 2_000)) return;
        (logged, loggedStep) = (now, step);
        Log.Info(Status, mod);
    }

    // Ends it at its next Report. Neither onDone nor onFailed runs.
    public void Stop() => stop = true;

    void Begin(Action work, Action? onDone, Action<Exception>? onFailed) => Task.Run(() =>
    {
        long began = Environment.TickCount64;
        Exception? why = null;
        try
        {
            work();
        }
        catch (Exception e)
        {
            why = e;
        }
        // Not halfway through a frame: whoever sees IsDone may count on onDone having run.
        GameLoop.Run(() =>
        {
            if (why is OperationCanceledException && stop) state = (int)GameJobState.Stopped;
            else if (why != null)
            {
                error = why.Message.Split('\n')[0];
                Log.Error($"{Name} failed: {why}", mod);
                try
                {
                    onFailed?.Invoke(why);
                }
                finally
                {
                    state = (int)GameJobState.Failed;
                }
                return;
            }
            else
            {
                progress = 1;
                try
                {
                    onDone?.Invoke();
                }
                finally
                {
                    state = (int)GameJobState.Done;
                }
            }
            Log.Info($"{Status}, after {(Environment.TickCount64 - began) / 1000f:0.0} s", mod);
        });
    });
}

public enum GameJobState { Running, Done, Failed, Stopped }
