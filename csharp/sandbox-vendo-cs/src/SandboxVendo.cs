using System;
using System.Runtime.InteropServices;
using H3Lib;
using H3Lib.Unity;
using Vendo = H3Game.Footlong.Vendo;
using VendOS = H3Game.Footlong.VendOS.VendOS;
using FivR = H3Game.Footlong.VendOS.FivR.FivR;
using UnityEngine = H3Game.UnityEngine;

namespace SandboxVendoCs;

// Sandbox Vendo in C#: a second vendo in the hub that runs in sandbox mode. Same logic and the
// same log lines (tag "SandboxVendo") as the C++ mods/sandbox-vendo 0.2.0, so the two logs diff.
//
//   1. OnLoad hooks VendOS.Start; Unity calls it as each vendo starts up.
//   2. Just before a vendo starts, its Vendo is cloned (Object.Instantiate) and the copy moved to
//      the side. If Start shows it isn't the hub vendo, the copy is destroyed again.
//   3. When the copy's VendOS starts, it is switched from hub mode to sandbox mode.
public sealed unsafe class SandboxVendo : Mod
{
    // Where the copy goes, relative to the hub vendo: metres along its right / forward / up axes.
    // A vendo is about 2.5 m wide; 1.2 m made the two overlap.
    const float OffsetRight = 3.0f, OffsetForward = 0.0f, OffsetUp = 0.0f;

    static delegate* unmanaged<nint, nint, void> origStart;

    static nint cloneVendOS;    // VendOS of the copy kept as the sandbox vendo
    static nint sourceVendOS;   // the hub VendOS that was copied

    // Every VendOS copy made, recorded BEFORE the original's Start runs: if that Start throws, the
    // code after it never runs, and the copy must still never be copied itself (0.1.2's row of vendos).
    static readonly nint[] copies = new nint[64];
    static int copyCount;

    protected override void OnLoad()
    {
        // Look up every class the hook uses now, so a missing one fails here (mod inactive) rather
        // than inside the hook. Generated wrappers find each method the first time it's called.
        _ = VendOS.GameClass;
        _ = Vendo.GameClass;
        _ = FivR.GameClass;
        _ = UnityEngine.Transform.GameClass;
        _ = UnityEngine.GameObject.GameClass;
        _ = UnityEngine.Object.GameClass;

        // Chains with other mods hooking VendOS.Start (MODR): each calls the pointer it found.
        Hook.Install(VendOS.Methods.Start,
            (delegate* unmanaged<nint, nint, void>)&StartHook, o => origStart = (delegate* unmanaged<nint, nint, void>)o);
        Log.Info("hooked VendOS.Start");
    }

    static void RememberCopy(nint vendos) => copies[copyCount++ % copies.Length] = vendos;

    static bool IsCopy(nint vendos)
    {
        for (int i = 0; i < copies.Length && i < copyCount; i++)
            if (copies[i] == vendos) return true;
        return false;
    }

    static int B(bool b) => b ? 1 : 0;

    [UnmanagedCallersOnly]
    static void StartHook(nint self, nint method)
    {
        // The original must run exactly once, even if our code throws before reaching it.
        bool ran = false;
        try
        {
            OnStart(self, method, ref ran);
        }
        catch (Exception e)
        {
            Log.Error("VendOS.Start hook", e);
            if (!ran) origStart(self, method);
        }
    }

    static void RunOriginal(nint self, nint method, ref bool ran)
    {
        ran = true;
        origStart(self, method);
    }

    static void OnStart(nint self, nint method, ref bool ran)
    {
        var vendos = new VendOS(self);

        if (IsCopy(self))
        {
            if (self == cloneVendOS)
            {
                // The copy's Start sets the mode from the scene (hub), so switch to sandbox after it.
                RunOriginal(self, method, ref ran);
                vendos.InHubMode = false;
                vendos.InSandboxMode = true;
                Log.Info($"copy started, switched to sandbox (hub={B(vendos.InHubMode)} sandbox={B(vendos.InSandboxMode)})");
            }
            else
            {
                // A copy whose original's Start failed: leave it a normal vendo, don't copy it.
                Log.Error($"copy 0x{self:x} starting without a finished original; not copying it");
                RunOriginal(self, method, ref ran);
            }
            return;
        }

        // A vendo is known to be the hub's only after its Start, but the copy must be made before
        // (Start fills the home screen; copying after gave every app twice). So copy every vendo,
        // then destroy the copy unless this turns out to be the hub.
        Vendo? copy = null;
        nint copyVendOS = 0;
        if (self != sourceVendOS) copy = CloneVendo(vendos, out copyVendOS);
        if (copy != null) RememberCopy(copyVendOS);

        RunOriginal(self, method, ref ran);

        bool hub = vendos.InHubMode;
        Log.Info($"VendOS.Start 0x{self:x} hub={B(hub)} sandbox={B(vendos.InSandboxMode)}");

        if (copy == null) return;
        if (hub)
        {
            sourceVendOS = self;
            cloneVendOS = copyVendOS;
            Log.Info("kept the copy as the sandbox vendo");
        }
        else
        {
            UnityEngine.Object.Destroy(copy.gameObject);
        }
    }

    static Vendo? CloneVendo(VendOS vendos, out nint copyVendOS)
    {
        copyVendOS = 0;
        Vendo? vendo = vendos.Vendo;
        if (vendo == null)
        {
            Log.Error("VendOS has no Vendo before Start, nothing to copy");
            return null;
        }

        // The settings panel in a new save's first room is also a Vendo with a VendOS in hub mode, but has no FivR app.
        if (vendo.GetComponentInChildren(FivR.GameClass.TypeObject, true) == null)
        {
            Log.Info("no FivR app, so not a real vendo; not copying it");
            return null;
        }

        Vendo? copy = Vendo.From(UnityEngine.Object.Instantiate(vendo));
        if (copy == null)
        {
            Log.Error("Instantiate returned null");
            return null;
        }

        UnityEngine.Transform src = vendo.transform!;
        Vector3 p = src.position;
        Vector3 q = p + src.right * OffsetRight + src.forward * OffsetForward + src.up * OffsetUp;
        copy.transform!.position = q;

        VendOS? copyOS = copy._vendOS;
        if (copyOS == null || copyOS == vendos)
        {
            // The VendOS isn't inside the Vendo's object tree, so the copy still points at the original.
            Log.Error("copy shares the original VendOS; removing it");
            UnityEngine.Object.Destroy(copy.gameObject);
            return null;
        }
        Log.Info($"copied vendo: {p} -> {q}");
        copyVendOS = copyOS;
        return copy;
    }
}
