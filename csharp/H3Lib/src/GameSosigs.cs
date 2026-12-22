using System;
using System.Collections.Generic;
using System.Linq;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using H3Lib.Unity;

namespace H3Lib;

// The game's Sosigs.
//
//   GameSosigs.WhenAppears(sosig => ...);      // these two from anywhere, OnLoad included
//   GameSosigs.WhenDies(sosig => ...);
//   Sosig? s = GameSosigs.Spawn(GameSosigs.Find("...")!, position, AIManager_Team.Hostile);
//
// The rest is for Unity's thread only.
public static class GameSosigs
{
    // The ones that are in the scene now, dead bodies included. A new one joins in the frame after.
    public static IEnumerable<Sosig> All => AIManager.I?.sosigs?.Where(s => s != null).Select(s => s!) ?? [];

    public static List<SosigProfile> Profiles => GameContent.All<SosigProfile>();

    // By its id (extref://...), the game's name for it or the one players see. Capitals don't matter.
    public static SosigProfile? Find(string name)
    {
        List<SosigProfile> all = Profiles;
        bool Is(string? s) => string.Equals(s, name, StringComparison.OrdinalIgnoreCase);
        return all.Find(p => Is(p.name)) ?? all.Find(p => Is(p.DisplayName)) ?? all.Find(p => Is(p.RefId.RefId));
    }

    // loot: whether it has things to take when it is dead. Null where the scene can't have Sosigs.
    public static Sosig? Spawn(SosigProfile profile, Vector3 position, AIManager_Team team, bool loot = true) =>
        AIManager.I?.SpawnSosigNonDeterminstic(profile, position, Quaternion.identity, team, !loot);

    // --- events ------------------------------------------------------------------------------------

    static readonly object adding = new();
    static volatile Action<Sosig>[] appears = [];
    static volatile Action<Sosig>[] dies = [];
    static bool watching;

    // The ones we have seen. Weak: an address can be used again later.
    static readonly List<GcHandle> known = new();
    static GcHandle? manager;
    static int lastCount, frames;

    // For each new one: spawned, or placed in the scene like the ones in the hub.
    public static void WhenAppears(Action<Sosig> action)
    {
        lock (adding) appears = [.. appears, action];
        Watch();
    }

    public static void WhenDies(Action<Sosig> action)
    {
        lock (adding) dies = [.. dies, action];
        Watch();
    }

    static void Watch()
    {
        lock (adding)
        {
            if (watching) return;
            watching = true;
        }
        GameLoop.EveryFrame(Look);
    }

    static void Look()
    {
        AIManager? now = AIManager.I;
        if (now == null) return;
        if (manager?.Target != now.Ptr)
        {
            manager?.Dispose();
            manager = GcHandle.Weak(now);
            lastCount = -1;
            // The game tells about spawned ones at once; the list below also has the placed ones.
            now.ListenOnSosigSpawned(s => { if (s != null) Meet(s); });
        }
        int count = now.sosigs?.Count ?? 0;
        if (count == lastCount && ++frames < 60) return;
        lastCount = count;
        frames = 0;
        foreach (GcHandle old in known)
            if (old.Target == 0) old.Dispose();
        known.RemoveAll(k => k.Target == 0);
        foreach (Sosig s in All.ToArray()) Meet(s);
    }

    static void Meet(Sosig sosig)
    {
        if (known.Exists(k => k.Target == sosig.Ptr)) return;
        H3Game.Footlong.AI.SosigBody? body = sosig.body;
        if (body == null) return;   // not set up yet; the next look finds it
        known.Add(GcHandle.Weak(sosig));
        if (!body.Dead)
        {
            GameListener? listener = null;
            listener = body.ListenOnDie(() =>
            {
                listener?.Stop();
                Tell(dies, sosig, "when a Sosig died");
            });
        }
        Tell(appears, sosig, "when a Sosig appeared");
    }

    static void Tell(Action<Sosig>[] actions, Sosig sosig, string where)
    {
        foreach (Action<Sosig> action in actions)
        {
            try
            {
                action(sosig);
            }
            catch (Exception e)
            {
                Log.Error(where, e);
            }
        }
    }
}
