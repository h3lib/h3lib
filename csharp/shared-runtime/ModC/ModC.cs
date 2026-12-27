using System.Diagnostics;
using H3Lib;
using H3Game.Footlong;
using H3Game.Footlong.VendOS;

// Uses H3Lib's hooks, events and game loop next to TUNR, and measures what a frame costs.
public sealed class ModC : Mod
{
    static int frames, before, after, scenes;
    static long ticks;

    protected override void OnLoad()
    {
        Hook.After(VendOS.Methods.Start, (VendOS os) => Log.Info($"ModC: {os.name} started"));
        Hook.Before(Player.Methods.Update, (Player player) => { before++; });
        Hook.After(Player.Methods.Update, (Player player) => { after++; });
        GameLoop.WhenPlayerAppears(player => Log.Info($"ModC: player {player.name}, at {GamePlayer.Position}"));
        GameLoop.WhenSceneChanges(scene => Log.Info($"ModC: scene {scene.Name}, number {++scenes}"));
        GameLoop.EveryFrame(() =>
        {
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < 100; i++) _ = GamePlayer.Head?.position;
            ticks += Stopwatch.GetTimestamp() - start;
            frames++;
        });
        GameLoop.Every(10, () =>
        {
            Log.Info($"ModC: {frames} frames, hook before {before} and after {after}, 100 positions in {Stopwatch.GetElapsedTime(0, ticks).TotalMilliseconds / System.Math.Max(frames, 1):0.000} ms");
            (frames, before, after, ticks) = (0, 0, 0, 0);
        });
    }
}
