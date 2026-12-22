using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.AI;
using H3Game.Footlong.Content;
using H3Game.Unity.Entities;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// Guesses of the guide about Sosigs (in the hub) and about doors and turrets (in a Facility run, "machines=on").
static class SosigGuesses
{
    static Action<string, bool> check = null!;
    static HookListener? friendly;

    public static void Run(Action<string, bool> c)
    {
        check = c;
        Part("stats", Stats);
        Part("mending", Mending);
        After(4, "walking", Walking);
        After(9.5f, "a sound", Sound);
    }

    static void Part(string name, Action run)
    {
        try
        {
            run();
        }
        catch (Exception e)
        {
            Log.Error($"Sosig guesses, {name}", e);
            check($"Sosig guesses, {name}: {e.Message}", false);
        }
    }

    static void After(float seconds, string name, Action run) => GameLoop.After(seconds, () => Part(name, run));

    static Sosig Dummy(float side, float ahead = 1.5f, AIManager_Team team = AIManager_Team.Friendly)
    {
        SosigProfile profile = GameSosigs.Find("SProfile_SoSecGuard_T1")!;
        Sosig made = GameSosigs.Spawn(profile, GamePlayer.Position + new Vector3(side, 0.2f, ahead), team, loot: false)!;
        GcHandle.KeepForever(made);
        return made;
    }

    static void Stats()
    {
        Sosig one = Dummy(1.5f), two = Dummy(-1.5f);
        After(0.5f, "stats", () =>
        {
            SosigStatsProfile stats = one.stats!;
            Log.Info($"stats {stats.name}: {string.Join(", ", Enum.GetValues<SosigStats>().Select(s => $"{s} {one.GetStat(s)}"))}; resistance {stats.DamageResistance}, threshold {stats.DamageThreshold}, mustard {stats.MustardVolume}, bleeding {stats.BleedingMultiplier}");
            foreach (IGrouping<(float, float), SosigStatsProfile> g in GameContent.All<SosigProfile>().Select(p => p.Stats.Asset).OfType<SosigStatsProfile>().GroupBy(s => (s.DamageResistance, s.DamageThreshold)))
                Log.Info($"resistance {g.Key.Item1}, threshold {g.Key.Item2}: {string.Join(", ", g.Select(s => s.name).Distinct().Take(8))}");

            int asked = 0, before = one.GetStat(SosigStats.Grit);
            GameListener more = one.ListenModifyStats((stat, value) =>
            {
                asked++;
                if (stat == SosigStats.Grit) value.Value += 5;
            });
            int with = one.GetStat(SosigStats.Grit), other = two.GetStat(SosigStats.Grit);
            more.Stop();
            int after = one.GetStat(SosigStats.Grit);
            Log.Info($"grit {before}, with ListenModifyStats {with} (asked {asked}), the other one {other}, afterwards {after}");
            check("GetStat goes through ModifyStats", asked > 0 && with > before && after == before);

            bool same = one.stats!.Ptr == two.stats!.Ptr;
            int real = stats.Grit;
            stats.Grit = real + 3;
            int spread = two.GetStat(SosigStats.Grit);
            stats.Grit = real;
            Log.Info($"stats shared: {same}; grit of the other after changing this one's stats: {other} -> {spread}");
            check("two of a kind share their stats", same && spread != other);
            one.DestroySosig(true, true);
            two.DestroySosig(true, true);
        });
    }

    static string State(Sosig s) => $"{s.body!.BodyState}, dead {s.Dead}, mustard {s.body.mustard:0}, {string.Join(" ", s.body.links!.Select(l => $"[{l!.name} {l.Integrity:0} exploded {l.IsExploded} broken {l.IsJointBroken} severed {l.IsJointSevered}]"))}";

    // Breaks a joint and bursts a link, then puts them back.
    static void Mending()
    {
        Sosig sosig = Dummy(0, 2.5f);
        After(0.5f, "mending", () =>
        {
            Log.Info($"whole: {State(sosig)}");
            SosigLink legs = sosig.body!.links![1]!, head = sosig.body.links[3]!;   // the lowest link has no joint of its own to mend
            head.BreakJoint();
            string broken = State(sosig);
            head.RestoreJoint();
            Log.Info($"joint broken: {broken}; RestoreJoint: {State(sosig)}");
            check("RestoreJoint mends a joint", !head.IsJointBroken);
            After(0.5f, "bursting", () =>
            {
                legs.Explode(1);
                string burst = State(sosig);
                After(0.5f, "whole again", () =>
                {
                    sosig.body.UnExplodeLink(legs, true);
                    Log.Info($"link burst: {burst}; UnExplodeLink: {State(sosig)}");
                    check("UnExplodeLink", !legs.IsExploded);
                    After(1.5f, "standing", () =>
                    {
                        Log.Info($"1.5 s later: {State(sosig)}");
                        sosig.DestroySosig(true, true);
                    });
                });
            });
        });
    }

    static void Walking()
    {
        Sosig sosig = Dummy(1, 2);
        After(0.4f, "walking", () =>
        {
            sosig.brain!.RemoveAllBehaviors();
            SosigLocomotor legs = sosig.locomotor!;
            Log.Info($"speeds: normal {legs.normalSpeed}, run {legs.runSpeed}, walk {legs.walkSpeed}, crouch {legs.crouchSpeed}");
            Vector3 Here() => sosig.body!.CoreLink!.transform!.position;
            (string, bool, bool)[] ways = [("walking", false, true), ("neither", false, false), ("running", true, false)];
            float[] speeds = new float[3];
            for (int i = 0; i < 3; i++)
            {
                int n = i;
                After(i * 1.4f, "walking", () =>
                {
                    (string name, legs.Running, legs.Walking) = ways[n];
                    legs.MoveTo(GameWorld.StandingPlace(Here() + new Vector3(n % 2 == 0 ? 6 : -6, 0, 0), 4) ?? GamePlayer.Position);
                    Vector3 last = Here();
                    for (int k = 1; k <= 13; k++)   // its best speed, as it has to turn round first
                    {
                        int step = k;
                        After(step * 0.1f, "walking", () =>
                        {
                            speeds[n] = MathF.Max(speeds[n], (Here() - last).magnitude / 0.1f);
                            last = Here();
                            if (step < 13) return;
                            Log.Info($"{name}: up to {speeds[n]:0.00} m/s, at its place {legs.AtDestination}");
                            if (n < 2) return;
                            check("runs faster than it walks", speeds[2] > speeds[0]);
                            sosig.DestroySosig(true, true);
                        });
                    }
                });
            }
        });
    }

    public static string Sees(Sosig s)
    {
        Vector3 eye = s.body!.links![3]!.transform!.position, to = GamePlayer.Head!.position - eye, way = to / to.magnitude;
        return $"behavior {s.brain!.CurrentBehavior?.name}, threat {s.brain.HasMainThreat}, hears above {s.brain.hearingThreshold:0.00}, looks {s.body.CoreLink!.transform!.forward}, {to.magnitude:0.0} m from the player, between them {GameWorld.Ray(eye + way * 0.4f, way, to.magnitude - 0.6f)?.Object.name ?? "nothing"}";
    }

    // Looking away from the player: a shot it hears from one side, then from its own side.
    static void Sound()
    {
        GamePlayer.Invincible = true;
        Vector3 at = GamePlayer.Position + GamePlayer.Facing * 3;
        Sosig sosig = GameSosigs.Spawn(GameSosigs.Find("SProfile_SoSecGuard_T1")!, GameWorld.StandingPlace(at, 2) ?? at, AIManager_Team.Hostile, loot: false, facing: GamePlayer.Facing)!;
        GcHandle.KeepForever(sosig);
        After(1, "a sound", () =>
        {
            Log.Info($"before a sound: {Sees(sosig)}");
            PerceivableSoundProfile shot = AIManager.I!.defaultSounds!.gunshotSupersonic.Asset!;
            Log.Info($"a gun's shot, {shot.name}: volume {shot._baseVolume}, at most {shot._maxVolume}, {shot._maxDistance} m, {shot._soundType}");
            AIManager.I.SoundEvent(shot, sosig.body!.CoreLink!.transform!.position + new Vector3(3, 0, 3), AIManager_Team.Friendly);
            for (int i = 1; i <= 3; i++) After(i * 0.8f, "a sound", () => Log.Info($"after a shot: {Sees(sosig)}"));
            After(2.8f, "a sound", () =>
            {
                sosig.DestroySosig(true, true);
                GamePlayer.Invincible = false;
            });
        });
    }

    // In a Facility run.
    public static void Machines(Action<string, bool> c, Action then)
    {
        check = c;
        After(21, "the end", then);
        After(16, "a sound", Sound);
        Part("doors", Doors);
        Part("turrets", Turrets);
    }

    static void Doors()
    {
        Door[] all = GameObjects.All<Door>();
        Log.Info($"{all.Length} doors: {string.Join(", ", all.Select(d => $"{d.name} open {d.IsOpen} locked {d.IsLocked} can lock {d.CanLock}"))}");
        if (all.FirstOrDefault(d => !d.IsLocked && !d.IsOpen) is { } door)
        {
            int heard = 0;
            door.ListenOnStateChanged(_ => heard++);
            door.SetOpen(true);
            After(1.5f, "a door", () =>
            {
                bool open = door.IsOpen, fully = door.IsFullyOpen;
                door.ToggleOpen();
                After(1.5f, "a door", () =>
                {
                    Log.Info($"{door.name}: SetOpen(true) open {open}, fully {fully}; ToggleOpen: open {door.IsOpen}; heard {heard}");
                    check("SetOpen and ToggleOpen", open && !door.IsOpen);
                    if (!door.CanLock) return;
                    door.SetLocked(true);
                    door.SetOpen(true);
                    After(1, "a locked door", () => Log.Info($"SetLocked(true): locked {door.IsLocked}, then SetOpen(true): open {door.IsOpen}"));
                });
            });
        }
        if (all.FirstOrDefault(d => d.IsLocked) is not { } shut) return;
        shut.SetOpen(true);
        After(1.5f, "a locked door", () =>
        {
            bool open = shut.IsOpen;
            shut.SetLocked(false);
            bool still = shut.IsLocked;
            shut.SetOpen(true);
            After(1.5f, "an unlocked door", () => Log.Info($"locked {shut.name}: SetOpen(true) open {open}; SetLocked(false): locked {still}, SetOpen(true) open {shut.IsOpen}"));
        });
    }

    static unsafe EntityManager Manager()
    {
        Il2CppClass world = Il2CppClass.Find("Unity.Entities", "World");
        nint now = world.Method("get_DefaultGameObjectInjectionWorld").InvokeRaw(0, null);
        return *(EntityManager*)Il2Cpp.Unbox(world.Method("get_EntityManager").InvokeRaw(now, null));
    }

    // The AI only reads the side when a turret starts, so later is too late.
    public static void FriendlyTurrets() =>
        friendly = Hook.Before(TurretFloorCeiling.Methods.Start, (TurretFloorCeiling turret) =>   // TurretBase's own is never heard
        {
            turret.team = AIManager_Team.Friendly;
            Log.Info($"{turret.name} made friendly before it starts");
        });

    static string About(TurretBase t) => $"{t.name} team {t.team}, target {t.HasMainThreat}, blind {t.IsBlind}, raised {t.GetComponent<TurretFloorCeiling>()?.raised}, only in an alert {t.GetComponent<TurretFloorCeiling>()?.onlyActiveDuringSecurityAlert}";

    // A friendly and a hostile Sosig before a turret, whose side is changed half way.
    static void Turrets()
    {
        TurretBase[] all = GameObjects.All<TurretBase>();
        Log.Info($"{all.Length} turrets: {string.Join("; ", all.Select(About))}");
        if (all.Length == 0) return;
        TurretBase turret = all.FirstOrDefault(t => t.GetComponent<TurretFloorCeiling>()?.onlyActiveDuringSecurityAlert == false) ?? all[0];
        if (turret.GetComponent<TurretFloorCeiling>() is { } hidden) hidden.onlyActiveDuringSecurityAlert = false;
        Vector3 eye = (turret.visionPosition ?? turret.transform!).position;
        Vector3 floor = GameWorld.StandingPlace(eye + turret.transform!.forward * 3 - new Vector3(0, 1.5f, 0), 5) ?? eye;
        // The turret's side was changed before it started (FriendlyTurrets); the Sosig's own side a moment after it appears,
        // which the turret doesn't notice.
        (AIManager_Team Side, AIManager_Team? Then, bool Write, bool Shot)[] rounds =
        [
            (AIManager_Team.Friendly, null, false, false),
            (AIManager_Team.Hostile, null, false, true),
            (AIManager_Team.Friendly, AIManager_Team.Hostile, false, false),
            (AIManager_Team.Friendly, AIManager_Team.Hostile, true, false),
        ];
        for (int i = 0; i < rounds.Length; i++)
        {
            (AIManager_Team side, AIManager_Team? then, bool write, bool shot) = rounds[i];
            After(1 + i * 3.6f, "a turret", () =>
            {
                Sosig target = GameSosigs.Spawn(GameSosigs.Find("SProfile_SoSecGuard_T1")!, floor, side, loot: false)!;
                GcHandle.KeepForever(target);
                After(0.1f, "a turret", () =>
                {
                    target.brain!.RemoveAllBehaviors();
                    if (then is { } now) target.team = now;
                    if (write) target.Write(target.AIEntity, Manager());
                });
                After(3.3f, "a turret", () =>
                {
                    bool hit = target.Dead || target.body!.mustard < 99;
                    Log.Info($"turret made friendly, Sosig {side}, then {then}, written {write}: hit {hit}, dead {target.Dead}, mustard {target.body!.mustard:0}; {About(turret)}");
                    check($"a friendly turret and a {side} Sosig, then {then}", hit == shot);
                    target.DestroySosig(true, true);
                });
            });
        }
    }
}
