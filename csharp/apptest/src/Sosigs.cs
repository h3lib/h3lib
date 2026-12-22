using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.Content;

namespace AppTest;

// GameContent and GameSosigs: makes a friendly Sosig, kills it and clears it away.
static class Sosigs
{
    static readonly List<string> heard = [];

    public static void Listen()
    {
        GameSosigs.WhenAppears(s => heard.Add($"new {s.Ptr:x}"));
        GameSosigs.WhenDies(s => heard.Add($"died {s.Ptr:x}"));
        GameSosigs.WhenDies(_ => throw new InvalidOperationException("on purpose, for a Sosig"));
    }

    public static void Run(Action<string, bool> check)
    {
        List<SceneDef> scenes = GameContent.All<SceneDef>();
        check($"scenes: {string.Join(", ", scenes.Select(s => s.Name))}", scenes.Any(s => s.Name == "Hub"));
        check($"items as content: {GameContent.All<ItemDef>().Count}, in the item list {GameItems.All.Count()}", GameContent.All<ItemDef>().Count >= GameItems.All.Count());
        check("by id", GameContent.Find<SceneDef>("extref://footlong.base/SceneDef_Hub")?.Name == "Hub" && GameContent.Find<ItemDef>("extref://footlong.base/SceneDef_Hub") == null);

        List<SosigProfile> profiles = GameSosigs.Profiles;
        Log.Info($"{profiles.Count} Sosigs: {string.Join(", ", profiles.Select(p => $"{p.name} = {p.DisplayName}"))}");
        SosigProfile profile = profiles.First(p => p.ShowInSosigSpawnGun);
        check($"found {profile.name}", GameSosigs.Find(profile.name!.ToUpperInvariant()) == profile && GameSosigs.Find("nobody") == null);

        check($"placed in the hub: {string.Join(", ", GameSosigs.All.Select(s => s.profile?.DisplayName))}; heard {string.Join(", ", heard)}",
            GameSosigs.All.Any() && GameSosigs.All.All(s => heard.Count(h => h == $"new {s.Ptr:x}") == 1));
        heard.Clear();
        int before = GameSosigs.All.Count();
        Player player = Player.I!;
        Vector3 at = player.transform!.position + new Vector3(1.5f, 0.2f, 1.5f);
        Sosig sosig = GameSosigs.Spawn(profile, at, AIManager_Team.Friendly, loot: false)!;
        Vector3 is_ = sosig.transform!.position;
        check($"spawned {sosig.name} at {is_}, asked {at}", sosig.Alive && sosig.profile == profile && MathF.Abs(is_.x - at.x) < 0.5f && MathF.Abs(is_.z - at.z) < 0.5f);
        check($"heard: {string.Join(", ", heard)}", heard.SequenceEqual([$"new {sosig.Ptr:x}"]));
        GcHandle.KeepForever(sosig);
        GameLoop.After(1, () =>
        {
            check($"Sosigs in the scene: {before}, then {GameSosigs.All.Count()}", GameSosigs.All.Count() == before + 1 && GameSosigs.All.Contains(sosig));
            sosig.body!.Die(default);
            GameLoop.After(0.5f, () =>
            {
                check($"killed: {string.Join(", ", heard.Skip(1))}, dead {sosig.Dead}", heard.Skip(1).SequenceEqual([$"died {sosig.Ptr:x}"]) && sosig.Dead);
                sosig.DestroySosig(true, true);
            });
        });
    }
}
