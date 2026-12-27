using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace SharedRuntime;

public static unsafe class Host
{
    static int failed;

    // Called by native/host.c. Puts a function for a thread of the game's own in callback.
    public static void Start(string mods, out nint callback)
    {
        Shared.Say($"hello from {RuntimeInformation.FrameworkDescription} on {RuntimeInformation.RuntimeIdentifier}, {Environment.ProcessorCount} cores");
        foreach (string file in Directory.GetFiles(mods, "*.dll").Order())
        {
            Try($"load {Path.GetFileName(file)}", () =>
            {
                Assembly mod = AssemblyLoadContext.Default.LoadFromAssemblyPath(file);
                foreach (Type type in mod.GetTypes().Where(t => typeof(ISharedMod).IsAssignableFrom(t))) ((ISharedMod)Activator.CreateInstance(type)!).Load();
                return "ok";
            });
        }
        Try("both mods share one library", () => Shared.Mods == "ModA, ModB" ? "yes" : throw new Exception(Shared.Mods));
        Try("exceptions", () =>
        {
            try { throw new InvalidOperationException("on purpose"); }
            catch (InvalidOperationException e) { return e.Message; }
        });
        Try("a null reference", () =>
        {
            string? nothing = null;
            try { return nothing!.Length.ToString(); }
            catch (NullReferenceException) { return "caught"; }
        });
        Try("code made while running", () =>
        {
            var made = new DynamicMethod("add", typeof(int), [typeof(int), typeof(int)]);
            ILGenerator il = made.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Add);
            il.Emit(OpCodes.Ret);
            return $"2 + 3 = {made.CreateDelegate<Func<int, int, int>>()(2, 3)}";
        });
        Try("speed", () =>
        {
            Sum(1000);
            var watch = Stopwatch.StartNew();
            long sum = Sum(100_000_000);
            return $"100 million steps in {watch.ElapsedMilliseconds} ms ({sum})";
        });
        Try("garbage collection", () =>
        {
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < 200_000; i++) GC.KeepAlive(new byte[200]);
            GC.Collect();
            return $"40 MB made and collected in {watch.ElapsedMilliseconds} ms, {GC.GetTotalMemory(true) / 1048576f:0.0} MB left";
        });
        Try("tasks", () => Later.Thread().Result);
        Try("H3Lib", () => StartH3Lib(mods + "/h3"));
        callback = (nint)(delegate* unmanaged<void>)&FromTheGame;
    }

    // What ModHost does for each mod today, once for all of them.
    static string StartH3Lib(string mods)
    {
        var watch = Stopwatch.StartNew();
        H3Lib.Log.SetTag("SharedRt");
        if (!H3Lib.Il2Cpp.Init()) throw new Exception("il2cpp isn't there");
        H3Lib.GameTask.Start();
        string started = "";
        foreach (string file in Directory.GetFiles(mods, "*.dll").Order())
        {
            foreach (Type type in AssemblyLoadContext.Default.LoadFromAssemblyPath(file).GetTypes().Where(t => t.IsSubclassOf(typeof(H3Lib.Mod))))
            {
                var mod = (H3Lib.Mod)Activator.CreateInstance(type)!;
                mod.Id = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                mod.Version = "0";
                H3Lib.Il2Cpp.WithThread(() => { mod.RunSetup(); mod.RunLoad(); mod.RunLateLoad(); });
                started += $" {mod.Id}";
            }
        }
        return $"H3Lib {H3Lib.H3LibInfo.Version} with{started}, in {watch.ElapsedMilliseconds} ms";
    }

    static long Sum(int steps)
    {
        long sum = 0;
        for (int i = 0; i < steps; i++) sum += i ^ (sum >> 3);
        return sum;
    }

    static void Try(string what, Func<string> test)
    {
        try { Shared.Say($"ok: {what}: {test()}"); }
        catch (Exception e)
        {
            failed++;
            Shared.Say($"FAILED: {what}: {e}");
        }
    }

    [UnmanagedCallersOnly]
    static void FromTheGame()
    {
        Try("a call from a native thread", () => { GC.Collect(); return $"thread {Environment.CurrentManagedThreadId}"; });
        // The game goes on; collect now and then to see whether both get along.
        for (int i = 0; i < 75; i++)
        {
            Thread.Sleep(1000);
            for (int n = 0; n < 50_000; n++) GC.KeepAlive(new byte[200]);
            GC.Collect();
        }
        Shared.Say($"all done, {failed} failed");
    }
}

static class Later
{
    public static async Task<string> Thread()
    {
        await Task.Delay(50);
        return $"on thread {Environment.CurrentManagedThreadId}";
    }
}
