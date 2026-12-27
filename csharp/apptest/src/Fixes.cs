using System;
using System.Linq;
using System.Runtime.CompilerServices;
using H3Lib;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// What a review of the library found: stopping, wrong kinds, destroyed objects, exceptions in the game's code.
static unsafe class Fixes
{
    static int late, stoppedFrames, stoppedPlayers;

    public static void Listen()
    {
        GameLoop.WhenPlayerAppears(_ => stoppedPlayers++).Stop();
        GameListener? every = null;
        every = GameLoop.EveryFrame(() => { if (++stoppedFrames == 3) every!.Stop(); });
    }

    public static void Run(Action<string, bool> check)
    {
        check($"stopped: a player listener {stoppedPlayers}, every frame after 3: {stoppedFrames}", stoppedPlayers == 0 && stoppedFrames == 3);
        string game = UnityEngine.Application.version!, missing = "";
        try
        {
            Player.GameClass.Method("NoSuchMethod");
        }
        catch (MissingMemberException e)
        {
            missing = e.Message;
        }
        bool other = game != H3LibInfo.MadeFor;
        check($"game {H3LibInfo.Game}, made for {H3LibInfo.MadeFor}; missing: {missing}", H3LibInfo.Game == game && missing.Contains("Player::NoSuchMethod() not found")
            && missing.Contains(H3LibInfo.MadeFor) == other && missing.Contains(game) == other);
        check("a reference to another kind is null", GameRef<ItemDef>.To("extref://footlong.base/SceneDef_Hub").Asset == null
            && GameRef<SceneDef>.To("extref://footlong.base/SceneDef_Hub").Asset?.Name == "Hub");

        UnityEngine.GameObject thing = GameItems.Spawn(GameItems.Find("AK74")!, Player.I!.transform!.position)!;
        FirearmBase gun = thing.GetComponentInChildren<FirearmBase>()!;
        GcHandle.KeepForever(gun);
        bool alive = gun.IsAlive();
        UnityEngine.Object.DestroyImmediate(thing);
        check($"alive {alive}, destroyed {gun.IsAlive()}, none {((FirearmBase?)null).IsAlive()}", alive && !gun.IsAlive() && !((FirearmBase?)null).IsAlive());

        bool threw = false;
        try
        {
            _ = gun.transform!.position;
        }
        catch (Il2CppException)
        {
            threw = true;
        }
        check("the game's exception comes out as ours", threw);

        // Told about the Sosigs that are here already.
        GameListener l = GameSosigs.WhenAppears(_ => late++);
        GameLoop.After(1.5f, () =>
        {
            int here = GameSosigs.All.Count();
            check($"a late listener heard of {late} Sosigs, {here} here", late >= 3);
            l.Stop();
        });
        Weak();
    }

    // Does Unity keep the C# half of a Transform or GameObject that is in the scene?
    static void Weak()
    {
        (GcHandle transform, GcHandle go, GcHandle script) = Make();
        GameLoop.After(0.5f, () =>
        {
            for (int i = 0; i < 3; i++) Collect();
            Log.Info($"after a collection, in the scene: Transform {(transform.Target != 0 ? "kept" : "gone")}, GameObject {(go.Target != 0 ? "kept" : "gone")}, script {(script.Target != 0 ? "kept" : "gone")}");
            Player.I!.transform!.Find("h3lib weak test")?.gameObject!.Destroy();
        });
    }

    static void Destroy(this UnityEngine.GameObject go) => UnityEngine.Object.Destroy(go);

    [MethodImpl(MethodImplOptions.NoInlining)]
    static (GcHandle, GcHandle, GcHandle) Make()
    {
        nint raw = UnityEngine.GameObject.GameClass.New();
        UnityEngine.GameObject.GameClass.Method(".ctor", "System.String").Invoke(raw, Il2Cpp.String("h3lib weak test"));
        var go = new UnityEngine.GameObject(raw);
        go.transform!.SetParent(Player.I!.transform, false);
        var script = go.AddComponent<UnityEngine.UI.LayoutElement>();
        return (GcHandle.Weak(go.transform!), GcHandle.Weak(go), GcHandle.Weak(script));
    }

    static void Collect() => Il2Cpp.Api.gc_collect(2);
}
