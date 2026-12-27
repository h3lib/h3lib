using System.Runtime.InteropServices;
using System.Text;

namespace SharedRuntime;

// What a shared H3Lib would be: one copy, with one memory, for every mod.
public static unsafe class Shared
{
    static readonly List<string> mods = [];

    public static event Action<string>? Joined;

    public static int Join(string name)
    {
        mods.Add(name);
        Joined?.Invoke(name);
        return mods.Count;
    }

    public static string Mods => string.Join(", ", mods);

    [DllImport("liblog.so")]
    static extern int __android_log_write(int priority, byte* tag, byte* text);

    public static void Say(string text)
    {
        fixed (byte* tag = "SharedRt\0"u8)
        fixed (byte* line = Encoding.UTF8.GetBytes(text + "\0")) __android_log_write(4, tag, line);
    }
}

public interface ISharedMod
{
    void Load();
}
