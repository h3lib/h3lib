using System;
using System.Runtime.InteropServices;

namespace HelloCs;

// The few native calls this test needs. __android_log_write (not the variadic _print) so no varargs
// cross the managed/native boundary.
static unsafe class Native
{
    public const int LogInfo = 4, LogError = 6;

    [DllImport("liblog.so")]
    static extern int __android_log_write(int prio, byte* tag, byte* text);

    [DllImport("libdl.so")]
    public static extern nint dlopen(byte* name, int flags);

    [DllImport("libdl.so")]
    public static extern nint dlsym(nint handle, byte* name);

    public const int RTLD_NOW = 2, RTLD_NOLOAD = 4;

    static readonly byte[] Tag = "HelloCs\0"u8.ToArray();

    public static void Log(int prio, string text)
    {
        byte[] utf8 = new byte[System.Text.Encoding.UTF8.GetByteCount(text) + 1];
        System.Text.Encoding.UTF8.GetBytes(text, 0, text.Length, utf8, 0);
        fixed (byte* t = Tag)
        fixed (byte* m = utf8)
            __android_log_write(prio, t, m);
    }

    public static void Info(string text) => Log(LogInfo, text);
    public static void Error(string text) => Log(LogError, text);

    public static nint Sym(nint lib, string name)
    {
        byte[] n = System.Text.Encoding.ASCII.GetBytes(name + "\0");
        fixed (byte* p = n) return dlsym(lib, p);
    }

    // Copies a C# string into unmanaged memory that is never freed (names passed to il2cpp lookups).
    public static byte* CString(string s) => (byte*)Marshal.StringToCoTaskMemUTF8(s);
}
