using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HelloCs;

// Test mod: does a NativeAOT C# .so load under H3MP2's loader and Venture, and can managed code run
// on the game's thread? Each step logs under the tag "HelloCs":
//   setup        -> the loader called into C# at all (runtime starts on this first call)
//   load         -> il2cpp found, class Footlong.VendOS.VendOS found, VendOS.Start hooked
//   VendOS.Start -> our hook ran on Unity's main thread, then called the original
// It changes nothing in the game.
static unsafe class Mod
{
    const string Id = "hellocs", Version = "0.1.0";

    [StructLayout(LayoutKind.Sequential)]
    struct CModInfo
    {
        public byte* id;
        public byte* version;
        public ulong version_long;
    }

    // Only the first two fields of il2cpp's MethodInfo.
    [StructLayout(LayoutKind.Sequential)]
    struct MethodInfo
    {
        public nint methodPointer;
        public nint virtualMethodPointer;
    }

    static delegate* unmanaged<nint> il2cpp_domain_get;
    static delegate* unmanaged<nint, nuint*, nint*> il2cpp_domain_get_assemblies;
    static delegate* unmanaged<nint, nint> il2cpp_assembly_get_image;
    static delegate* unmanaged<nint, byte*, byte*, nint> il2cpp_class_from_name;
    static delegate* unmanaged<nint, byte*, int, MethodInfo*> il2cpp_class_get_method_from_name;

    static delegate* unmanaged<nint, MethodInfo*, void> origStart;
    static int startCalls;

    [UnmanagedCallersOnly(EntryPoint = "setup")]
    static void Setup(CModInfo* info)
    {
        info->id = Native.CString(Id);
        info->version = Native.CString(Version);
        info->version_long = 0;
        Native.Info($"setup: C# NativeAOT mod {Id} {Version} running, {RuntimeInformation.FrameworkDescription}, {RuntimeInformation.ProcessArchitecture}");
    }

    [UnmanagedCallersOnly(EntryPoint = "load")]
    static void Load()
    {
        try
        {
            if (Install()) Native.Info("load: hooked VendOS.Start");
            else Native.Error("load: setup failed, mod inactive");
        }
        catch (Exception e)
        {
            // An exception must never cross back into native code.
            Native.Error("load threw: " + e);
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "late_load")]
    static void LateLoad() => Native.Info("late_load");

    static bool Install()
    {
        nint lib;
        fixed (byte* name = "libil2cpp.so\0"u8) lib = Native.dlopen(name, Native.RTLD_NOW | Native.RTLD_NOLOAD);
        if (lib == 0)
        {
            Native.Error("libil2cpp.so is not loaded");
            return false;
        }

        il2cpp_domain_get = (delegate* unmanaged<nint>)Native.Sym(lib, "il2cpp_domain_get");
        il2cpp_domain_get_assemblies = (delegate* unmanaged<nint, nuint*, nint*>)Native.Sym(lib, "il2cpp_domain_get_assemblies");
        il2cpp_assembly_get_image = (delegate* unmanaged<nint, nint>)Native.Sym(lib, "il2cpp_assembly_get_image");
        il2cpp_class_from_name = (delegate* unmanaged<nint, byte*, byte*, nint>)Native.Sym(lib, "il2cpp_class_from_name");
        il2cpp_class_get_method_from_name = (delegate* unmanaged<nint, byte*, int, MethodInfo*>)Native.Sym(lib, "il2cpp_class_get_method_from_name");
        if (il2cpp_domain_get == null || il2cpp_domain_get_assemblies == null || il2cpp_assembly_get_image == null ||
            il2cpp_class_from_name == null || il2cpp_class_get_method_from_name == null)
        {
            Native.Error("missing il2cpp exports");
            return false;
        }

        nint vendos = FindClass("Footlong.VendOS", "VendOS");
        if (vendos == 0) return false;
        Native.Info($"found Footlong.VendOS.VendOS at 0x{vendos:x}");

        MethodInfo* start;
        fixed (byte* n = "Start\0"u8) start = il2cpp_class_get_method_from_name(vendos, n, 0);
        if (start == null || start->methodPointer == 0)
        {
            Native.Error("VendOS.Start not found");
            return false;
        }

        // Same pointer swap as h3lib::hook; chains with Sandbox Vendo and MODR.
        delegate* unmanaged<nint, MethodInfo*, void> hook = &StartHook;
        origStart = (delegate* unmanaged<nint, MethodInfo*, void>)start->methodPointer;
        if (start->virtualMethodPointer == start->methodPointer) start->virtualMethodPointer = (nint)hook;
        start->methodPointer = (nint)hook;
        return true;
    }

    static nint FindClass(string ns, string name)
    {
        nuint count = 0;
        nint* assemblies = il2cpp_domain_get_assemblies(il2cpp_domain_get(), &count);
        byte* cns = Native.CString(ns);
        byte* cname = Native.CString(name);
        for (nuint i = 0; i < count; i++)
        {
            nint k = il2cpp_class_from_name(il2cpp_assembly_get_image(assemblies[i]), cns, cname);
            if (k != 0) return k;
        }
        Native.Error($"class {ns}.{name} not found");
        return 0;
    }

    [UnmanagedCallersOnly]
    static void StartHook(nint self, MethodInfo* method)
    {
        try
        {
            int n = ++startCalls;
            Native.Info($"VendOS.Start #{n} on {self:x} (managed thread {Environment.CurrentManagedThreadId}); GC gen0 count {GC.CollectionCount(0)}");
            // Allocate a bit and collect, to see the GC survive running inside the game.
            if (n == 1)
            {
                var junk = new object[10000];
                for (int i = 0; i < junk.Length; i++) junk[i] = new byte[64];
                GC.Collect();
                Native.Info($"GC.Collect ok, gen0 count {GC.CollectionCount(0)}");
            }
        }
        catch (Exception e)
        {
            Native.Error("hook threw: " + e);
        }
        origStart(self, method);
    }
}
