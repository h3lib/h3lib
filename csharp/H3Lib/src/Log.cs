using System;

namespace H3Lib;

// Android log (logcat; Venture copies it into its runtime log) under the mod's tag, which the
// build sets from <H3ModTag> in the mod's .csproj. Read on PC with: grep "\[MyTag\]" <runtime log>
public static unsafe class Log
{
    const int PrioInfo = 4, PrioWarn = 5, PrioError = 6;

    public static string Tag => ModIdentity.Current.Tag;

    public static void Info(string text) => Write(PrioInfo, text, ModIdentity.Current);
    public static void Warn(string text) => Write(PrioWarn, text, ModIdentity.Current);
    public static void Error(string text) => Write(PrioError, text, ModIdentity.Current);

    // Logs an exception with its stack trace.
    public static void Error(string what, Exception e) => Write(PrioError, $"{what}: {e}", ModIdentity.Of(e));

    // For what the library notices about a mod while none of that mod's code runs.
    internal static void Info(string text, ModIdentity mod) => Write(PrioInfo, text, mod);
    internal static void Error(string text, ModIdentity mod) => Write(PrioError, text, mod);

    // For what the library does by itself, which another mod's hook can be the start of.
    internal static void Own(string text, bool warn = false) => Write(warn ? PrioWarn : PrioInfo, text, ModIdentity.Library);

    // Where it goes in a game on PC.
    internal static Action<int, string, string>? OnPc;

    static void Write(int prio, string text, ModIdentity mod)
    {
        if (OperatingSystem.IsWindows())
        {
            OnPc?.Invoke(prio, mod.Tag, text);
            return;
        }
        byte[] msg = Native.Utf8Z(text);
        fixed (byte* t = mod.TagBytes)
        fixed (byte* m = msg)
            Native.__android_log_write(prio, t, m);
    }
}
