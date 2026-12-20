using System;
using System.Runtime.InteropServices;
using H3Lib;
using VendOS = H3Game.Footlong.VendOS.VendOS;

namespace HelloCs;

// Test mod for H3Lib's C# side. Changes nothing in the game; logs under "HelloCs":
//   setup        -> H3Lib started the mod (logged by ModHost)
//   load         -> VendOS.Start hooked through the typed wrapper
//   VendOS.Start -> the hook runs on Unity's main thread, reads the vendo's state and position
//                   through the wrappers, forces a garbage collection once, then calls the original
public sealed unsafe class HelloMod : Mod
{
    static delegate* unmanaged<nint, nint, void> origStart;
    static int startCalls;

    protected override void OnLoad()
    {
        origStart = (delegate* unmanaged<nint, nint, void>)Hook.Install(VendOS.Methods.Start,
            (delegate* unmanaged<nint, nint, void>)&StartHook);
        Log.Info($"hooked {VendOS.Methods.Start}");
    }

    protected override void OnLateLoad() => Log.Info("late_load");

    [UnmanagedCallersOnly]
    static void StartHook(nint self, nint method)
    {
        try
        {
            int n = ++startCalls;
            var vendos = new VendOS(self);
            Log.Info($"VendOS.Start #{n} on {self:x} (managed thread {Environment.CurrentManagedThreadId}), " +
                     $"at {vendos.Vendo?.transform.position}; GC gen0 count {GC.CollectionCount(0)}");
            if (n == 1)
            {
                var junk = new object[10000];
                for (int i = 0; i < junk.Length; i++) junk[i] = new byte[64];
                GC.Collect();
                Log.Info($"GC.Collect ok, gen0 count {GC.CollectionCount(0)}");
            }
        }
        catch (Exception e)
        {
            Log.Error("StartHook", e);
        }

        origStart(self, method);

        try
        {
            var vendos = new VendOS(self);
            Log.Info($"after Start: hub={vendos.InHubMode} sandbox={vendos.InSandboxMode}, " +
                     $"vendo pooper {vendos.Vendo?.Pooper}, shelf extended {vendos.Vendo?.SpawnShelfExtended}");
        }
        catch (Exception e)
        {
            Log.Error("StartHook after", e);
        }
    }
}
