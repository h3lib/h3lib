using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Threading;
using System.Threading.Tasks;

namespace H3Lib;

static class Tasks
{
    public static async Task<int> Sum(int to) =>
        (await Task.WhenAll(Enumerable.Range(0, to).Select(async i => { await Task.Delay(5); return i; }))).Sum();
}

// What native/host.c of the mod H3Lib calls, here with checks instead of mods.
static unsafe class SharedHost
{
#pragma warning disable CS0649   // native/check.c fills it in
    struct Host
    {
        public delegate* unmanaged<int, byte*, void> Report;
        public delegate* unmanaged<delegate* unmanaged<void>, int, int*, int> Storm;
        public delegate* unmanaged<int> StillOurs;
        public int Finished;
    }
#pragma warning restore CS0649

    static string Folder => Path.GetDirectoryName(typeof(SharedHost).Assembly.Location)!;

    static Host* host;
    static int threadCalls, threadErrors;
    static long sum;

    static void Start(nint given, out nint lateLoad)
    {
        host = (Host*)given;
        lateLoad = (nint)(delegate* unmanaged<void>)&LateLoad;
        Say($"{RuntimeInformation.FrameworkDescription} on {RuntimeInformation.RuntimeIdentifier}, {Environment.ProcessorCount} processors");
        Check("code is compiled while running", () => RuntimeFeature.IsDynamicCodeCompiled);
        Check("speed", () =>
        {
            Work(1_000_000);
            var watch = Stopwatch.StartNew();
            sum += Work(200_000_000);
            Say($"200 million steps in {watch.ElapsedMilliseconds} ms");
            return watch.ElapsedMilliseconds < 2000;   // an interpreter needs far longer
        });
        Check("exceptions", () =>
        {
            try { throw new InvalidOperationException("on purpose"); }
            catch (InvalidOperationException e) { return e.StackTrace!.Contains("Start"); }
        });
        Check("null references are caught, 1000 times", () =>
        {
            int caught = 0;
            for (int i = 0; i < 1000; i++)
                try { sum += Length(null!); }
                catch (NullReferenceException) { caught++; }
            return caught == 1000;
        });
        Check("dividing by zero is caught", () =>
        {
            try { sum += Divide(1, 0); return false; }
            catch (DivideByZeroException) { return true; }
        });
        Check("new code can be made", () =>
        {
            var method = new DynamicMethod("Twice", typeof(int), [typeof(int)]);
            ILGenerator il = method.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldc_I4_2);
            il.Emit(OpCodes.Mul);
            il.Emit(OpCodes.Ret);
            return method.CreateDelegate<Func<int, int>>()(21) == 42;
        });
        Check("tasks and async", () => Tasks.Sum(50).GetAwaiter().GetResult() == 1225);
        Check("a file can be written and read", () =>
        {
            string file = Path.Combine(Folder, "check.txt");
            File.WriteAllText(file, "é");
            bool same = File.ReadAllText(file) == "é";
            File.Delete(file);
            return same;
        });
        Check("H3Lib.dll, loaded from memory as a mod is", CompileH3Lib);
        Check("threads of the game in C#, stopped by its collector, while .NET collects", Storm);
        Check("its signals are left alone", () => host->StillOurs() == 1);
        host->Finished = 1;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static long Work(int steps)
    {
        long all = 0;
        for (int i = 0; i < steps; i++) all += i ^ (all >> 3);
        return all;
    }

    [MethodImpl(MethodImplOptions.NoInlining)] static int Length(string text) => text.Length;
    [MethodImpl(MethodImplOptions.NoInlining)] static int Divide(int a, int b) => a / b;

    // Compiles much of the real library; nothing in it is run.
    static bool CompileH3Lib()
    {
        using var file = new MemoryStream(File.ReadAllBytes(Path.Combine(Folder, "H3Lib.dll")));
        Assembly library = AssemblyLoadContext.Default.LoadFromStream(file);
        var watch = Stopwatch.StartNew();
        int compiled = 0;
        var errors = new List<string>();
        foreach (Type type in library.GetTypes().Where(t => t.Namespace?.StartsWith("H3Lib") == true && !t.ContainsGenericParameters))
            foreach (MethodInfo method in type.GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance))
            {
                // A DllImport has nothing to compile, and asking for its body throws.
                if (method.IsAbstract || method.ContainsGenericParameters || method.Attributes.HasFlag(MethodAttributes.PinvokeImpl)) continue;
                try { RuntimeHelpers.PrepareMethod(method.MethodHandle); compiled++; }
                catch (Exception e) { errors.Add($"{type.Name}.{method.Name}: {e.GetType().Name}: {e.Message}"); }
            }
        Say($"{compiled} methods of H3Lib compiled in {watch.ElapsedMilliseconds} ms");
        foreach (string e in errors.Take(5)) Say($"not compiled: {e}");
        return compiled > 1000 && errors.Count == 0;
    }

    static bool Storm()
    {
        int calls, small = GC.CollectionCount(0), full = GC.CollectionCount(GC.MaxGeneration), asked = 0, freed = 0;
        long made = GC.GetTotalAllocatedBytes();
        var over = new CancellationTokenSource();
        var collector = new Thread(() => { while (!over.IsCancellationRequested)
        {
            // The counters alone aren't proof: an object that is gone is.
            WeakReference old = Forgotten();
            GC.Collect();
            asked++;
            if (!old.IsAlive) freed++;
            Thread.Sleep(5);
        } });
        collector.Start();
        int stops = host->Storm(&FromGame, 10_000, &calls);
        over.Cancel();
        if (stops < 0) return false;   // the threads are stuck, and waiting for the collector could be too
        collector.Join();
        Say($"{stops} stops, {calls} calls into C#, {threadErrors} errors");
        Say($"asked for {asked} collections, {freed} freed the old object; counted {GC.CollectionCount(0) - small} small and {GC.CollectionCount(GC.MaxGeneration) - full} full; "
            + $"{(GC.GetTotalAllocatedBytes() - made) >> 20} MB made, {GC.GetTotalMemory(false) >> 20} MB in use");
        return stops > 1000 && freed > 100 && threadCalls == calls && threadErrors == 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference Forgotten() => new(new byte[1000]);

    [UnmanagedCallersOnly]
    static void FromGame()
    {
        try
        {
            var list = new List<string>();
            for (int i = 0; i < 100; i++) list.Add(i.ToString());
            if (list.Sum(int.Parse) != 4950) Interlocked.Increment(ref threadErrors);
            try { sum += Length(null!); Interlocked.Increment(ref threadErrors); }
            catch (NullReferenceException) { }
        }
        catch { Interlocked.Increment(ref threadErrors); }
        Interlocked.Increment(ref threadCalls);
    }

    [UnmanagedCallersOnly]
    static void LateLoad() => Say("ok: late_load");

    static void Check(string what, Func<bool> test)
    {
        try { Report(test(), what); }
        catch (Exception e) { Report(false, $"{what}: {e}"); }
    }

    static void Report(bool ok, string text) => Send(ok, ok ? $"ok: {text}" : text);

    static void Say(string text) => Send(true, text);

    static void Send(bool ok, string text)
    {
        nint utf8 = Marshal.StringToCoTaskMemUTF8(text);
        host->Report(ok ? 1 : 0, (byte*)utf8);
        Marshal.FreeCoTaskMem(utf8);
    }
}
