using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// GameWeenies, in the hub. The weenies here have no bomb. Two of a kind each time, one of them changed.
static class Weenies
{
    static readonly List<string> heard = [];
    static bool turnNew;

    public static void Listen()
    {
        GameWeenies.WhenAppears(w => heard.Add($"new {w.Ptr:x}"));
        GameWeenies.WhenDies(w => heard.Add($"died {w.Ptr:x}"));
        GameWeenies.WhenAppears(w => { if (turnNew && w.team == AIManager_Team.Hostile) GameWeenies.SetTeam(w, AIManager_Team.Friendly); });
        GameWeenies.WhenDies(_ => throw new InvalidOperationException("on purpose, for a weenie"));
    }

    public static void Run(Action<string, bool> check, Action<string, Vector3, Vector3> photo)
    {
        bool finished = false;   // a failure in a timer would otherwise go unnoticed
        GameLoop.After(70, () => check("the weenie tests came to their end", finished));
        List<ItemDef> kinds = GameWeenies.Kinds;
        foreach (ItemDef k in kinds)
        {
            ItemWeenieDef def = k.GetProperty<ItemWeenieDef>()!;
            Weenie? model = GameItems.Prefab(k)?.GetComponentInChildren<Weenie>(true);
            Log.Info($"weenie {k.name} = {GameItems.NameOf(k)}: {def.Class_}, {def.Tier}; health {model?._health}, speed {model?._defaultSpeed}, at most {model?._maxSpeed}, {model?._defaultBehavior}, {model?._threatResponse}, modules {string.Join(" ", model?._weenieModules?.Select(m => m == null ? "-" : Il2Cpp.ClassOf(m.Ptr).Name) ?? [])}");
        }
        check($"{kinds.Count} kinds of weenies", kinds.Count > 0);
        ItemDef kind = kinds.First(k => k.GetProperty<ItemWeenieDef>()!.Class_ == ItemWeenieDef_WeenieClass.Sensor);
        check($"found {kind.name}; a gun is no weenie", GameWeenies.Find(kind.name!.ToUpperInvariant())?.Ptr == kind.Ptr && GameWeenies.Find("AK74") == null
            && GameWeenies.Spawn(GameItems.With<ItemFirearmDef>().First(), GamePlayer.Position, AIManager_Team.Friendly) == null);

        heard.Clear();
        int before = GameWeenies.All.Count();
        Weenie Make(float side, AIManager_Team team)
        {
            Vector3 at = GamePlayer.Position + new Vector3(side, 1.6f, 2);
            Weenie made = GameWeenies.Spawn(kind, at, team, GamePlayer.Position - at)!;
            GcHandle.KeepForever(made);
            GameItems.KeepOutOfStorage(made.gameObject!);
            return made;
        }
        // Each looks at the player from 2 m away, one after the other; only the hostile one should mind.
        Weenie friend = Make(-1, AIManager_Team.Friendly);
        check($"the kind of a spawned one: {GameWeenies.KindOf(friend)?.name}", GameWeenies.KindOf(friend)?.Ptr == kind.Ptr);
        bool friendMinds = false, enemyMinds = false;
        GameListener watch = GameLoop.EveryFrame(() => { if (friend.IsAlive()) friendMinds |= friend.HasMainThreat; });
        GameLoop.After(2.5f, () =>
        {
            watch.Stop();
            check($"weenies in the scene: {before}, then {GameWeenies.All.Count()}", GameWeenies.All.Count() == before + 1);
            check($"heard: {string.Join(", ", heard)}", heard.SequenceEqual([$"new {friend.Ptr:x}"]));
            Weenie enemy = Make(1, AIManager_Team.Hostile);
            GameLoop.After(0.5f, () =>
            {
                Vector3 there = enemy.transform!.position;
                photo("weenie", there + (GamePlayer.Position + new Vector3(0, 1.6f, 0) - there) * 0.4f, there);
            });
            GameListener watchEnemy = GameLoop.EveryFrame(() => { if (enemy.IsAlive()) enemyMinds |= enemy.HasMainThreat; });
            GameLoop.After(2.5f, () =>
            {
                watchEnemy.Stop();
                check($"minds the player: the hostile one {enemyMinds}, the friendly one {friendMinds}", enemyMinds && !friendMinds);
                Sides(check, enemy, side => Make(1, side), () =>
                {
                    heard.Clear();
                    enemy.Destruct();
                    GameLoop.After(0.5f, () =>
                    {
                        check($"destroyed: {string.Join(", ", heard)}; {GameWeenies.All.Count()} left", heard.SequenceEqual([$"died {enemy.Ptr:x}"]) && GameWeenies.All.Count() == before + 1);
                        Health(check, friend, Make(1, AIManager_Team.Friendly), () => finished = true);
                    });
                });
            });
        });
    }

    // The hostile one is made friendly: it should leave the player alone. Then a new friendly one, as the first has flown off, is made hostile.
    static void Sides(Action<string, bool> check, Weenie turned, Func<AIManager_Team, Weenie> another, Action then)
    {
        void Watch(Weenie turned, float seconds, Action<bool> seen)
        {
            bool minds = false;
            GameListener watch = GameLoop.EveryFrame(() => { if (turned.IsAlive()) minds |= turned.HasMainThreat; });
            GameLoop.After(seconds, () => { watch.Stop(); seen(minds); });
        }
        GameWeenies.SetTeam(turned, AIManager_Team.Friendly);
        GameLoop.After(0.3f, () => Watch(turned, 2, minds =>
        {
            check($"made friendly, it minds the player: {minds}", !minds);
            Weenie second = another(AIManager_Team.Friendly);
            GameLoop.After(0.3f, () =>
            {
                bool before = second.HasMainThreat;
                GameWeenies.SetTeam(second, AIManager_Team.Hostile);
                Watch(second, 2.5f, now =>
                {
                    check($"a friendly one made hostile minds the player: before {before}, now {now}", !before && now);
                    second.Destruct();
                    GameLoop.After(0.5f, () =>
                    {
                        turnNew = true;   // as a mod would, see Listen
                        Weenie third = another(AIManager_Team.Hostile);
                        Watch(third, 2.5f, minds =>
                        {
                            turnNew = false;
                            check($"a hostile one made friendly as it appears: team {third.team}, minds the player {minds}", third.team == AIManager_Team.Friendly && !minds);
                            third.Destruct();
                            GameLoop.After(0.5f, then);
                        });
                    });
                });
            });
        }));
    }

    // Side by side before a hostile Sosig that doesn't shoot: one friendly from the start, one turned, one still hostile. New ones each time, as they fly off.
    static void Notice(Action<string, bool> check, Action then, int round = 1)
    {
        ItemDef kind = GameWeenies.Find("WeenieBot_Shrieker")!;
        GamePlayer.Invincible = true;
        Vector3 at = GamePlayer.Position + GamePlayer.Facing * 3;
        Sosig sosig = GameSosigs.Spawn(GameSosigs.Find("SProfile_SoSecGuard_T1")!, GameWorld.StandingPlace(at, 2) ?? at, AIManager_Team.Hostile, loot: false)!;
        GcHandle.KeepForever(sosig);
        Vector3 middle = sosig.transform!.position + new Vector3(0, 1.4f, 0), away = GamePlayer.Facing * -2;
        Weenie[] three = new Weenie[3];
        bool[] minds = new bool[3];
        for (int i = 0; i < 3; i++)
        {
            Vector3 from = middle + away + new Vector3((i - 1) * 0.6f, 0.2f, 0);
            three[i] = GameWeenies.Spawn(kind, from, i == 0 ? AIManager_Team.Friendly : AIManager_Team.Hostile, middle - from)!;
            GcHandle.KeepForever(three[i]);
            GameItems.KeepOutOfStorage(three[i].gameObject!);
        }
        string Of(Weenie w)
        {
            if (!w.IsAlive()) return "gone";
            Vector3 eye = w.transform!.position, to = sosig.body!.CoreLink!.transform!.position - eye, ahead = w.transform.forward;
            return $"team {w.team}, threat {w.HasMainThreat}, {to.magnitude:0.0} m from the Sosig, {(ahead.x * to.x + ahead.y * to.y + ahead.z * to.z) / to.magnitude:0.00} towards it";
        }
        GameLoop.After(0.3f, () =>
        {
            sosig.brain!.RemoveAllBehaviors();
            GameWeenies.SetTeam(three[1], AIManager_Team.Friendly);
            GameListener watch = GameLoop.EveryFrame(() =>
            {
                for (int i = 0; i < 2; i++) if (three[i].IsAlive()) minds[i] |= three[i].HasMainThreat;
            });
            foreach (float t in new[] { 0.5f, 1.5f }) GameLoop.After(t, () => Log.Info($"{t} s: friendly {Of(three[0])}; turned {Of(three[1])}; hostile {Of(three[2])}"));
            GameLoop.After(2.5f, () =>
            {
                watch.Stop();
                check($"round {round}, minds a hostile Sosig or weenie: friendly from the start {minds[0]}, turned {minds[1]}", minds[0] && minds[1]);
                sosig.DestroySosig(true, true);
                foreach (Weenie w in three) if (w.IsAlive()) w.Destruct();
                GameLoop.After(0.5f, () =>
                {
                    if (round < 3) { Notice(check, then, round + 1); return; }
                    GamePlayer.Invincible = false;
                    then();
                });
            });
        });
    }

    // The same damage to both; the one with less health should be destroyed.
    static void Health(Action<string, bool> check, Weenie weak, Weenie strong, Action then)
    {
        GameLoop.After(0.7f, () =>
        {
            float hit = strong._health * 0.2f;
            GameWeenies.SetHealth(weak, hit * 0.5f);
            foreach (Weenie w in new[] { weak, strong })
                w.ProcessDamage(new H3Game.Footlong.Damage.DamageSummary { amount = hit, position = w.transform!.position, normal = Vector3.up, direction = -Vector3.up });
            GameLoop.After(0.5f, () =>
            {
                check($"damage {hit}: with health {weak._health} destroyed {weak._isDestroyed}, with {strong._health} destroyed {strong._isDestroyed} (damage {weak._damageTaken}, {strong._damageTaken})", weak._isDestroyed && !strong._isDestroyed);
                check("heard of its end", heard.Contains($"died {weak.Ptr:x}") && !heard.Contains($"died {strong.Ptr:x}"));
                Speed(check, strong, then);
            });
        });
    }

    // How far one flies to guard a place 6 m off, at the normal speed and at three times that.
    static void Speed(Action<string, bool> check, Weenie weenie, Action then)
    {
        float normal = weenie._defaultSpeed;
        GameWeenies.SetSpeed(weenie, 3);
        float fast = weenie._defaultSpeed;
        GameWeenies.SetSpeed(weenie, 3);
        check($"speed {normal}, times 3: {fast}, asked twice: {weenie._defaultSpeed}", MathF.Abs(fast - normal * 3) < 0.01f && weenie._defaultSpeed == fast);
        GameWeenies.SetSpeed(weenie, 1);
        check($"normal again: {weenie._defaultSpeed}", MathF.Abs(weenie._defaultSpeed - normal) < 0.01f);

        weenie._defaultBehavior = Weenie_WeenieBehavior.GuardPoint;
        Vector3 start = weenie.transform!.position;
        weenie.SetGuardPoint(start + new Vector3(0, 0, 6));
        GameLoop.After(2, () =>
        {
            float slow = (weenie.transform!.position - start).magnitude;
            Vector3 second = weenie.transform.position;
            GameWeenies.SetSpeed(weenie, 3);
            weenie.SetGuardPoint(second + new Vector3(0, 0, -6));
            GameLoop.After(2, () =>
            {
                float quick = (weenie.transform!.position - second).magnitude;
                check($"flew {slow:0.00} m in 2 s, and {quick:0.00} m three times as fast", quick > slow * 1.5f);
                weenie.Destruct();
                Notice(check, () => Attack(check, then));
            });
        });
    }

    // Weenies with a blade and with a bomb, next to a Sosig that stands still. The blade's first round is the game's own: an enemy against your friend.
    static void Attack(Action<string, bool> check, Action then)
    {
        const AIManager_Team Us = AIManager_Team.Friendly, Them = AIManager_Team.Hostile;
        (string Kind, AIManager_Team First, bool Turn, AIManager_Team Sosig)[] rounds =
        [
            ("Meathack", Them, false, Us),
            ("Meathack", Them, true, Them),
            ("Detonator", Us, false, Them),
            ("Detonator", Them, true, Them),
            ("Detonator", Them, true, Us),
        ];
        bool[] hurt = new bool[rounds.Length];
        GamePlayer.Invincible = true;
        for (int i = 0; i < rounds.Length; i++)
        {
            int n = i;
            (string kind, AIManager_Team first, bool turn, AIManager_Team side) = rounds[i];
            GameLoop.After(0.1f + i * 7.5f, () =>
            {
                Vector3 at = GamePlayer.Position + GamePlayer.Facing * 3;
                Sosig sosig = GameSosigs.Spawn(GameSosigs.Find("SProfile_SoSecGuard_T1")!, GameWorld.StandingPlace(at, 2) ?? at, side, loot: false)!;
                GcHandle.KeepForever(sosig);
                Vector3 middle = sosig.transform!.position + new Vector3(0, 1.4f, 0), from = middle + (GamePlayer.Position - sosig.transform.position) * 0.6f;
                Weenie weenie = GameWeenies.Spawn(GameWeenies.Find("WeenieBot_" + kind)!, from, first, middle - from)!;
                GcHandle.KeepForever(weenie);
                GameItems.KeepOutOfStorage(weenie.gameObject!);
                WeenieMeathack? blade = weenie.GetComponentInChildren<WeenieMeathack>(true);
                float Parts() => sosig.body?.links?.Sum(l => l != null && l.IsAlive() ? l.Integrity : 0) ?? 0;
                bool minds = false;
                float nearest = 99, whole = 0, running = 0;
                GameListener? watch = null;
                GameLoop.After(0.3f, () =>
                {
                    sosig.brain!.RemoveAllBehaviors();
                    whole = Parts();
                    if (turn) GameWeenies.SetTeam(weenie, Us);
                    watch = GameLoop.EveryFrame(() =>
                    {
                        if (!weenie.IsAlive() || !sosig.IsAlive() || sosig.Dead) return;
                        minds |= weenie.HasMainThreat;
                        if (blade != null) running = MathF.Max(running, blade._enabledT);
                        nearest = MathF.Min(nearest, (weenie.transform!.position - sosig.body!.CoreLink!.transform!.position).magnitude);
                    });
                });
                GameLoop.After(6.5f, () =>
                {
                    watch?.Stop();
                    float parts = Parts();
                    hurt[n] = sosig.Dead || sosig.body!.mustard < 99 || parts < whole - 1;
                    Log.Info($"{kind}, {first}{(turn ? " turned friendly" : "")}, and a {side} Sosig: hurt {hurt[n]}, dead {sosig.Dead}, mustard {sosig.body!.mustard:0}, parts {whole:0} then {parts:0}; minds it {minds}, nearest {nearest:0.0} m, weenie alive {weenie.IsAlive() && !weenie._isDestroyed}, blade damage {blade?._damage}, running {running:0.0}");
                    sosig.DestroySosig(true, true);
                    if (weenie.IsAlive() && !weenie._isDestroyed) weenie.Destruct();
                    if (n < rounds.Length - 1) return;
                    GamePlayer.Invincible = false;
                    check($"a turned blade weenie does to an enemy what an enemy one does to a friend: {hurt[1]}, {hurt[0]}", hurt[0] == hurt[1]);
                    check($"a bomb weenie hurts an enemy: friendly from the start {hurt[2]}, turned {hurt[3]}; a friend {hurt[4]}", hurt[2] && hurt[3] && !hurt[4]);
                    then();
                });
            });
        }
    }
}
