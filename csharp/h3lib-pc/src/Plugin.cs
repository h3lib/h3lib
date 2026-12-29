using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using BepInEx;
using BepInEx.Logging;

namespace H3LibPC
{
    // Starts .NET 10 beside the game's own Mono and gives it H3Lib.dll, the same file as on Quest, which runs the mods made with it
    // (SharedHost.cs). Next to this DLL: H3Lib.dll and the folder "dotnet" with Microsoft's runtime. Mods are the same .qmod files as
    // on Quest, anywhere in BepInEx\plugins.
    [BepInPlugin("org.h3lib.pc", "H3Lib", "0.17.0")]
    public sealed unsafe class Plugin : BaseUnityPlugin
    {
        // SharedHost.cs has the same struct.
        [StructLayout(LayoutKind.Sequential)]
        struct PcStart
        {
            public IntPtr Log, Mods, Data;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate void LogFunction(int level, IntPtr tag, IntPtr text);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int Initialize(byte* exe, byte* name, int count, byte** keys, byte** values, out IntPtr host, out uint domain);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int CreateDelegate(IntPtr host, uint domain, byte* assembly, byte* type, byte* method, out IntPtr made);

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibraryExW(string path, IntPtr zero, uint flags);

        [DllImport("kernel32", CharSet = CharSet.Ansi)]
        static extern IntPtr GetProcAddress(IntPtr library, string name);

        static readonly LogFunction log = Say;
        static ManualLogSource lines;

        void Awake()
        {
            lines = Logger;
            try
            {
                Begin(Path.GetDirectoryName(Info.Location));
            }
            catch (Exception e)
            {
                Logger.LogError("H3Lib can't start, and no mod made with it runs: " + e);
            }
        }

        static void Begin(string here)
        {
            string dotnet = Path.Combine(here, "dotnet"), library = Path.Combine(here, "H3Lib.dll");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // H3Lib looks for classes in what is loaded, and Mono loads the game's DLLs when they are first needed.
            foreach (string dll in Directory.GetFiles(Paths.ManagedPath, "*.dll"))
            {
                try
                {
                    System.Reflection.Assembly.Load(Path.GetFileNameWithoutExtension(dll));
                }
                catch (Exception)
                {
                    // Not a .NET one, or for another system.
                }
            }
            long loaded = clock.ElapsedMilliseconds;

            const uint alsoLookBesideIt = 8;
            IntPtr clr = LoadLibraryExW(Path.Combine(dotnet, "coreclr.dll"), IntPtr.Zero, alsoLookBesideIt);
            if (clr == IntPtr.Zero) throw new FileNotFoundException($"{dotnet}\\coreclr.dll can't be loaded, error {Marshal.GetLastWin32Error()}");
            var initialize = Marshal.GetDelegateForFunctionPointer<Initialize>(GetProcAddress(clr, "coreclr_initialize"));
            var create = Marshal.GetDelegateForFunctionPointer<CreateDelegate>(GetProcAddress(clr, "coreclr_create_delegate"));
            string dlls = string.Join(";", Directory.GetFiles(dotnet, "*.dll").Where(IsManaged).Concat(new[] { library }));
            byte** keys = stackalloc byte*[] { Utf8("TRUSTED_PLATFORM_ASSEMBLIES"), Utf8("NATIVE_DLL_SEARCH_DIRECTORIES"), Utf8("System.Globalization.Invariant") };
            byte** values = stackalloc byte*[] { Utf8(dlls), Utf8(dotnet + "\\"), Utf8("true") };
            int result = initialize(Utf8(Paths.ExecutablePath), Utf8("h3lib"), 3, keys, values, out IntPtr host, out uint domain);
            if (result < 0) throw new InvalidOperationException($".NET didn't start: 0x{result:x8}");
            result = create(host, domain, Utf8("H3Lib"), Utf8("H3Lib.SharedHost"), Utf8("StartOnPc"), out IntPtr start);
            if (result < 0) throw new InvalidOperationException($"H3Lib.dll has no SharedHost.StartOnPc: 0x{result:x8}");
            long started = clock.ElapsedMilliseconds;

            var data = new PcStart
            {
                Log = Marshal.GetFunctionPointerForDelegate(log),
                Mods = (IntPtr)Utf8(Paths.PluginPath),
                Data = (IntPtr)Utf8(Path.Combine(Paths.ConfigPath, "H3Lib")),
            };
            ((delegate* unmanaged[Cdecl]<PcStart*, void>)start)(&data);
            lines.LogInfo($"ready: game's DLLs {loaded} ms, .NET {started - loaded} ms, mods {clock.ElapsedMilliseconds - started} ms");
        }

        static bool IsManaged(string dll)
        {
            try
            {
                System.Reflection.AssemblyName.GetAssemblyName(dll);
                return true;
            }
            catch (BadImageFormatException)
            {
                return false;
            }
        }

        static void Say(int level, IntPtr tag, IntPtr text)
        {
            string line = $"[{Marshal.PtrToStringUTF8(tag)}] {Marshal.PtrToStringUTF8(text)}";
            lines.Log(level == 6 ? LogLevel.Error : level == 5 ? LogLevel.Warning : LogLevel.Info, line);
        }

        // Never freed: there are a few, once.
        static byte* Utf8(string s) => (byte*)Marshal.StringToCoTaskMemUTF8(s);
    }
}
