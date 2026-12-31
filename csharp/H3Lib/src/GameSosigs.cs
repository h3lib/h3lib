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
//   GameSosigs.SetSkill(s!, SosigStats.Grit, 10);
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

    // loot: whether it has things to take when it is dead. facing: the way it looks, such as GamePlayer.Position -
    // position; without it, along the world's z. Null where the scene can't have Sosigs.
    public static Sosig? Spawn(SosigProfile profile, Vector3 position, AIManager_Team team, bool loot = true, Vector3? facing = null)
    {
        return AIManager.I?.SpawnSosigNonDeterminstic(profile, position, Turn(facing), team, !loot);
    }

    internal static Quaternion Turn(Vector3? facing)
    {
        if (facing is not { } way || (way.x == 0 && way.z == 0)) return Quaternion.identity;
        float half = MathF.Atan2(way.x, way.z) / 2;
        return new Quaternion(0, MathF.Sin(half), 0, MathF.Cos(half));
    }

    // --- skills ------------------------------------------------------------------------------------

    // Alacrity, Brawn, Perception, Reflex, Coordination, Grit or Nerve; the game's go from 1 to 10. Only for this Sosig,
    // until you stop the listener. Setting the same skill again counts from then on.
    public static GameListener SetSkill(Sosig sosig, SosigStats skill, int value) =>
        sosig.ListenModifyStats((which, level) => { if (which == skill) level.Value = value; });

    // The same for every Sosig of a kind, those that are here and those that come later. The kind itself stays as it is.
    public static GameListener SetSkill(SosigProfile kind, SosigStats skill, int value)
    {
        string? id = kind.RefId.RefId;
        List<(GcHandle Sosig, GameListener Skill)> changed = new();
        GameListener more = WhenAppears(sosig =>
        {
            if (sosig.profile?.RefId.RefId != id) return;
            foreach ((GcHandle gone, GameListener old) in changed.Where(c => c.Sosig.Target == 0))
            {
                old.Stop();
                gone.Dispose();
            }
            changed.RemoveAll(c => c.Sosig.Target == 0);
            changed.Add((GcHandle.Weak(sosig), SetSkill(sosig, skill, value)));
        });
        return new GameListener
        {
            Undo = () =>
            {
                more.Stop();
                foreach ((GcHandle sosig, GameListener one) in changed)
                {
                    one.Stop();
                    sosig.Dispose();
                }
                changed.Clear();
            },
        };
    }

    // --- events ------------------------------------------------------------------------------------

    static readonly object adding = new();
    static volatile Action<Sosig>[] appears = [];
    static volatile Action<Sosig>[] dies = [];
    static bool watching, complained;

    // The ones we have met, and which functions know them. Weak: an address can be used again later.
    sealed class Met(Sosig sosig)
    {
        public readonly GcHandle Sosig = GcHandle.Weak(sosig);
        public readonly HashSet<Action<Sosig>> Told = new();
        public Action<Sosig>[]? All;   // the functions there were when we last told them
        public GameListener? Death;
    }

    static readonly List<Met> known = new();
    static GcHandle? manager;
    static int lastCount, frames;

    // For each new one: spawned, or placed in the scene like the ones in the hub. Also for those that are
    // there already.
    public static GameListener WhenAppears(Action<Sosig> action)
    {
        lock (adding) appears = [.. appears, action];
        Watch();
        return new GameListener { Undo = () => { lock (adding) appears = GameLoop.Without(appears, action); } };
    }

    public static GameListener WhenDies(Action<Sosig> action)
    {
        lock (adding) dies = [.. dies, action];
        Watch();
        return new GameListener { Undo = () => { lock (adding) dies = GameLoop.Without(dies, action); } };
    }

    static void Watch()
    {
        lock (adding)
        {
            if (watching) return;
            watching = true;
        }
        GameLoop.EveryFrame(() =>
        {
            try
            {
                Look();
            }
            catch (Exception e)
            {
                // The game can be between two scenes; the next look may be fine.
                if (!complained) Log.Error("looking for Sosigs", e);
                complained = true;
            }
        });
    }

    static void Look()
    {
        AIManager? now = AIManager.I;
        if (now == null) return;
        if (manager?.Target != now.Ptr)
        {
            // The game tells about spawned ones at once; the list below also has the placed ones.
            now.ListenOnSosigSpawned(s => { if (s != null) Meet(s); });
            manager?.Dispose();
            manager = GcHandle.Weak(now);
            lastCount = -1;
        }
        int count = now.sosigs?.Count ?? 0;
        if (count == lastCount && ++frames < 60) return;
        lastCount = count;
        frames = 0;
        foreach (Met gone in known)
        {
            if (gone.Sosig.Target != 0) continue;
            gone.Death?.Stop();
            gone.Sosig.Dispose();
        }
        known.RemoveAll(k => k.Sosig.Target == 0);
        foreach (Sosig s in All.ToArray()) Meet(s);
    }

    static void Meet(Sosig sosig)
    {
        Met? met = known.Find(k => k.Sosig.Target == sosig.Ptr);
        if (met == null)
        {
            H3Game.Footlong.AI.SosigBody? body = sosig.body;
            if (body == null) return;   // not set up yet; the next look finds it
            met = new Met(sosig);
            if (!body.Dead)
            {
                met.Death = body.ListenOnDie(() =>
                {
                    met.Death?.Stop();
                    foreach (Action<Sosig> action in dies) Tell(action, sosig, "when a Sosig died");
                });
            }
            known.Add(met);
        }
        Action<Sosig>[] all = appears;
        if (met.All == all) return;
        met.All = all;
        foreach (Action<Sosig> action in all)
            if (met.Told.Add(action)) Tell(action, sosig, "when a Sosig appeared");
    }

    static void Tell(Action<Sosig> action, Sosig sosig, string where)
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
