using System;
using System.Globalization;
using System.Runtime.InteropServices;
using H3Lib;
using H3Lib.Unity;
using App = H3Game.Footlong.VendOS.App;
using VendOS = H3Game.Footlong.VendOS.VendOS;
using UnityEngine = H3Game.UnityEngine;

namespace ModrCs;

// MODR in C#: a VendOS app that lists the installed mods. Same steps and log lines (tag "MODR") as the
// C++ mods/modr 0.2.1, so the two logs diff.
//
// Just before each VendOS starts, its FivR app is copied (H3Lib's VendoApps does the copying), named
// MODR, given its own logo and colour, and its text reused for the mod list. VendOS then picks it up
// with the other apps.
public sealed unsafe class Modr : Mod
{
    static delegate* unmanaged<nint, nint, void> origStart;
    static string version = "";

    protected override void OnLoad()
    {
        version = Version;
        VendoApps.Init();
        // Chains with Sandbox Vendo's hook on the same method: each calls the pointer it found.
        origStart = (delegate* unmanaged<nint, nint, void>)Hook.Install(VendOS.Methods.Start,
            (delegate* unmanaged<nint, nint, void>)&StartHook);
        Log.Info("hooked VendOS.Start");
    }

    [UnmanagedCallersOnly]
    static void StartHook(nint self, nint method)
    {
        try
        {
            AddModr(new VendOS(self));
        }
        catch (Exception e)
        {
            Log.Error("adding MODR", e);
        }
        origStart(self, method);
    }

    // VendoApps.Add does all of this in one call; MODR takes the steps one by one so the debug switch in
    // <ModData>/modr.cfg can stop after any of them: step=N (1 copy FivR, 2 name+colour, 3 logo, 4 mod
    // list text; default 4) and assign=0 (keep FivR's icon). Read on every vendo start.
    static void AddModr(VendOS vendos)
    {
        UnityEngine.Transform? container = VendoApps.Container(vendos);
        if (container == null || VendoApps.Find(container, "MODR") != null) return;

        App? app = VendoApps.CopyFivR(container, "MODR");
        if (app == null) return;

        Config cfg = Config.Load(ModData.Combine("modr.cfg"));
        int step = Math.Clamp(cfg.GetInt("step", 4), 1, 4);
        Log.Info($"step {step} (1 copy, 2 name+colour, 3 logo, 4 text)");
        if (step >= 2) VendoApps.SetNameColor(app, "MODR", new Color(0.45f, 0.22f, 0.78f));
        if (step >= 3) SetLogo(app, cfg.GetInt("assign", 1) != 0);
        if (step < 4)
        {
            Log.Info($"MODR added to VendOS 0x{vendos.Ptr:x} at step {step}");
            return;
        }
        float size = VendoApps.SetTextPage(vendos, app, ModList.Build(version));
        Log.Info($"MODR added to VendOS 0x{vendos.Ptr:x} (text size {F1(size)})");
    }

    // Both icons are logged, to compare ours with FivR's.
    static void SetLogo(App app, bool assign)
    {
        Describe("FivR icon", app._appIcon);
        UnityEngine.Sprite? logo = VendoApps.MakeSprite(Logo.Width, Logo.Height, Logo.Draw());
        Describe("MODR logo", logo);
        if (logo == null || !assign) return;
        Log.Info("assigning MODR logo");
        app._appIcon = logo;
    }

    static void Describe(string label, UnityEngine.Sprite? sprite)
    {
        if (sprite?.texture is not { } tex)
        {
            Log.Info($"{label}: no sprite or texture");
            return;
        }
        Log.Info($"{label}: sprite '{sprite.name}' packed={B(sprite.packed)} ppu={F1(sprite.pixelsPerUnit)}; " +
                 $"texture '{tex.name}' {tex.width}x{tex.height} format={(int)tex.format} " +
                 $"graphicsFormat={(int)tex.graphicsFormat} mips={tex.mipmapCount} readable={B(tex.isReadable)}");
    }

    static int B(bool b) => b ? 1 : 0;
    static string F1(float v) => v.ToString("F1", CultureInfo.InvariantCulture);
}
