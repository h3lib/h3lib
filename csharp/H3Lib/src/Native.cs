using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

// bool is one byte and char two in every native signature and function pointer, as in C++.
// Without this, calling a function pointer that takes or returns bool would need marshalling.
[assembly: DisableRuntimeMarshalling]

namespace H3Lib;

// The libc/liblog calls H3Lib needs. __android_log_write rather than the variadic _print, so no
// varargs cross the managed/native boundary.
internal static unsafe class Native
{
    [DllImport("liblog.so")]
    public static extern int __android_log_write(int prio, byte* tag, byte* text);

    [DllImport("libdl.so")]
    public static extern nint dlopen(byte* name, int flags);

    [DllImport("libdl.so")]
    public static extern nint dlsym(nint handle, byte* name);

    // In native/original.c, linked into every mod; a library of its own for the shared runtime.
#if H3LIB_SHARED
    [DllImport("liboriginal.so")]
#else
    [DllImport("__Internal")]
#endif
    public static extern nint h3lib_invoke_real();

    public const int RTLD_NOW = 2, RTLD_NOLOAD = 4;

    public static nint Open(string name, int flags)
    {
        fixed (byte* n = Utf8Z(name)) return dlopen(n, flags);
    }

    public static nint Sym(nint lib, string name)
    {
        fixed (byte* n = Utf8Z(name)) return dlsym(lib, n);
    }

    // NUL-terminated UTF-8 copy of s, for passing to C.
    public static byte[] Utf8Z(string s)
    {
        byte[] b = new byte[Encoding.UTF8.GetByteCount(s) + 1];
        Encoding.UTF8.GetBytes(s, 0, s.Length, b, 0);
        return b;
    }

    // Unmanaged copy that is never freed: for strings handed to the loader (mod id, version).
    public static byte* Leak(string s) => (byte*)Marshal.StringToCoTaskMemUTF8(s);

    public static string? FromUtf8(byte* p) => p == null ? null : Marshal.PtrToStringUTF8((nint)p);
}
