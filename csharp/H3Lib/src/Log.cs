using System;

namespace H3Lib;

// Android log (logcat; Venture copies it into its runtime log) under the mod's tag, which the
// build sets from <H3ModTag> in the mod's .csproj. Read on PC with: grep "\[MyTag\]" <runtime log>
public static unsafe class Log
{
    const int PrioInfo = 4, PrioWarn = 5, PrioError = 6;

    static byte[] _tag = Native.Utf8Z("H3Lib");

    public static string Tag { get; private set; } = "H3Lib";

    internal static void SetTag(string tag)
    {
        Tag = tag;
        _tag = Native.Utf8Z(tag);
    }

    public static void Info(string text) => Write(PrioInfo, text);
    public static void Warn(string text) => Write(PrioWarn, text);
    public static void Error(string text) => Write(PrioError, text);

    // Logs an exception with its stack trace.
    public static void Error(string what, Exception e) => Write(PrioError, $"{what}: {e}");

    static void Write(int prio, string text)
    {
        byte[] msg = Native.Utf8Z(text);
        fixed (byte* t = _tag)
        fixed (byte* m = msg)
            Native.__android_log_write(prio, t, m);
    }
}
