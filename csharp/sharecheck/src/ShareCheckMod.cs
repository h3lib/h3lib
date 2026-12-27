using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using H3Game.Footlong;
using VendOS = H3Game.Footlong.VendOS.VendOS;
using Math = System.Math;
using H3Lib;

namespace ShareCheck;

// One H3Lib for several mods: is there one, does each mod keep its own name, and does the game keep running while .NET collects?
// "[ShareCheck] done, 0 failed" comes a minute after the hub is there.
public sealed class ShareCheckMod : Mod
{
    static int failed, frames, before, after, lateLoads;

    protected override void OnLoad()
    {
        Check("one H3Lib", AppDomain.CurrentDomain.GetAssemblies().Count(a => a.GetName().Name == "H3Lib") == 1);
        Check($"my name is {Id}, tag {Log.Tag}, menu title {WristMenu.Title}", Id == "sharecheck" && Log.Tag == "ShareCheck" && WristMenu.Title == "sharecheck");
        Check("no icon of mine", VendoIcon.BuiltIn("TUNR") == null);
        try
        {
            GameModel.BuiltIn("house");
            Check("no model of mine", false);
        }
        catch (FileNotFoundException e)
        {
            Check($"no model of mine: {e.Message}", e.Message.Contains("its models folder is empty"));
        }
        Hook.After(VendOS.Methods.Start, (VendOS os) => Log.Info($"{os.name} started"));
        Hook.Before(Player.Methods.Update, (Player player) => { before++; });
        Hook.After(Player.Methods.Update, (Player player) => { after++; });
        GameLoop.EveryFrame(() => frames++);
        // These must come out under this mod's name, though H3Lib logs them.
        GameLoop.WhenSceneChanges(scene => throw new InvalidOperationException($"on purpose, scene {scene.Name}"));
        Hook.After(VendOS.Methods.Start, (VendOS os) => throw new InvalidOperationException("on purpose, vendo"));
        GameLoop.WhenSceneChanges(scene => { if (scene.Name == "Hub") GameLoop.After(15, () => { WhatIsThere(); new Thread(Collect).Start(); }); });
        WristMenu.Button("Share check", () => Log.Info("pressed"));
    }

    protected override void OnLateLoad() => lateLoads++;

    static void WhatIsThere()
    {
        List<Assembly> mods = [.. AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetCustomAttribute<H3ModAttribute>() != null)];
        Log.Info($"mods on this H3Lib: {string.Join(", ", mods.Select(a => a.GetCustomAttribute<H3ModAttribute>()!.Id))}");
        Check("late_load came once", lateLoads == 1);
        Check($"{frames} frames, hook before {before} and after {after}", frames > 100 && Math.Abs(before - after) <= 1);
    }

    static void Collect()
    {
        int start = frames;
        for (int i = 0; i < 45; i++)
        {
            Thread.Sleep(1000);
            for (int n = 0; n < 50_000; n++) GC.KeepAlive(new byte[200]);
            GC.Collect();
        }
        Check($"{frames - start} frames while 450 MB were made and collected", frames - start > 45 * 60);
        Log.Info($"done, {failed} failed");
    }

    static void Check(string what, bool ok)
    {
        if (!ok) failed++;
        Log.Info($"{(ok ? "ok" : "FAILED")}: {what}");
    }
}
