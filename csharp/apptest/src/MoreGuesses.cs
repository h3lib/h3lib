using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.AI;
using H3Game.Footlong.Content;
using H3Game.Footlong.Damage;
using H3Game.Footlong.FirearmModules;
using H3Game.Footlong.Serialization;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// More of what the guide only guessed: Sosigs, the parts of a gun, pausing and clearing up. Most of it only logs,
// as we don't know what is right.
static class MoreGuesses
{
    static Action<string, bool> check = null!;

    public static void Run(Action<string, bool> c)
    {
        check = c;
        Part("gun parts", GunParts);
        Part("damage", Damage);
        Part("a dead Sosig", Dead);
        Part("numbers", Numbers);
        GameLoop.After(6, () => Part("pausing", Pausing));
        GameLoop.After(7.5f, () => Part("clearing up", ClearUp));
    }

    static void Part(string name, Action run)
    {
        try
        {
            run();
        }
        catch (Exception e)
        {
            Log.Error($"guesses, {name}", e);
            check($"guesses, {name}: {e.Message}", false);
        }
    }

    static void After(float seconds, string name, Action run) => GameLoop.After(seconds, () => Part(name, run));

    static T Keep<T>(T thing) where T : Il2CppObject
    {
        GcHandle.KeepForever(thing);
        return thing;
    }

    static void GunParts()
    {
        UnityEngine.GameObject made = Keep(GameItems.SpawnInFront(GameItems.Find("AK74")!, 1)!);
        FirearmBase gun = Keep(made.GetComponentInChildren<FirearmBase>()!);
        Magazine mag = Keep(GameGuns.AddMagazine(gun)!);
        ItemDef round = Keep(GameItems.Of(made)!.GetProperty<ItemFirearmDef>()!.DefaultRounds![0]!);
        bool a = mag.LoadWithRound(round, 3);
        int first = mag.RoundCount();
        bool b = mag.LoadWithRound(round, 2);
        int second = mag.RoundCount();
        bool c = mag.LoadWithRound(round, 500);
        Log.Info($"LoadWithRound 3: {a}, {first} in it; then 2: {b}, {second}; then 500: {c}, {mag.RoundCount()}");
        check("LoadWithRound loads a magazine in a gun", a && first == 3);

        CyclicBolt bolt = Keep(gun.GetCyclicBolt(0)!);
        Barrel barrel = Keep(gun.GetBarrel(0)!);
        Log.Info($"AK: barrel {barrel.barrelLengthMillimeter} mm, Length() {barrel.Length()}, gas {barrel.gasPortFactor}; bolt {bolt.mass}, at {bolt.PosNrm:0.00}; safe {gun.IsSafetyEngaged()}, cocked {gun.IsCocked()}");
        gun.SetSafetyEngaged(false);
        bool off = !gun.IsSafetyEngaged();
        gun.SetSafetyEngaged(true);
        check($"safety off {off} and on {gun.IsSafetyEngaged()}", off && gun.IsSafetyEngaged());
        gun.SetSafetyEngaged(false);
        gun.SetHammerCocked(true);
        bool cocked = gun.IsCocked();
        After(0.1f, "cocking", () =>
        {
            Log.Info($"SetHammerCocked(true): cocked {cocked} at once, {gun.IsCocked()} a moment later");
            check("racked", GameGuns.Rack(gun));
        });
        After(1, "racked", () =>
        {
            check($"after racking: bolt at {bolt.PosNrm:0.00}, loaded {GameGuns.IsLoaded(gun)}, cocked {gun.IsCocked()}, {mag.RoundCount()} in the magazine",
                bolt.PosNrm < 0.02f && GameGuns.IsLoaded(gun) && gun.IsCocked() && mag.RoundCount() == 9);
            Round? thrown = barrel.chamber!.Eject(false);
            check($"ejected {thrown?.name}; loaded {barrel.chamber.Loaded()}", thrown != null && !barrel.chamber.Loaded());
            if (thrown != null) UnityEngine.Object.Destroy(thrown.gameObject);
            UnityEngine.Object.Destroy(mag.gameObject);
            UnityEngine.Object.Destroy(made);
        });
    }

    static Sosig Dummy(float side)
    {
        SosigProfile profile = (GameSosigs.Find("SProfile_SoSecGuard_T1") ?? GameSosigs.Profiles.First(p => p.ShowInSosigSpawnGun));
        return Keep(GameSosigs.Spawn(profile, GamePlayer.Position + new Vector3(side, 0.2f, 1.5f), AIManager_Team.Friendly, loot: false)!);
    }

    static string State(Sosig s) => $"mustard {s.body!.mustard:0.0}, core {s.body.CoreLink!.Integrity:0.0} of {s.body.CoreLink.startIntegrity:0.0}, bleeding {s.body.bleedRate:0.0}, {s.body.BodyState}, dead {s.Dead}";

    static void Damage()
    {
        Sosig sosig = Dummy(1.5f);
        After(0.5f, "hurting it", () =>
        {
            string whole = State(sosig);
            int asked = 0;
            GameListener shield = Sosig.ListenModifyDamageResistGlobal(d =>
            {
                asked++;
                Log.Info($"damage as asked: amount {d.Value.summary.amount}, ignored {d.Value.ignored}, integrity {d.Value.integrityDamage}, stagger {d.Value.staggerDamage}, mustard {d.Value.mustardLossInstant}, bleed {d.Value.mustardBleed}");
                d.Value.summary.amount = 0;
                d.Value.ignored = true;
                d.Value.integrityDamage = d.Value.staggerDamage = d.Value.mustardLossInstant = d.Value.mustardBleed = d.Value.headTrauma = 0;
            });
            GameWorld.Hurt(sosig, 30);
            string shielded = State(sosig);
            shield.Stop();
            GameWorld.Hurt(sosig, 30);
            Log.Info($"whole: {whole}; hit with a shield ({asked} asked): {shielded}; without: {State(sosig)}");
            check("ListenModifyDamageResistGlobal can stop damage", asked > 0 && shielded == whole && State(sosig) != whole);

            Vector3 from = sosig.body!.transform!.position, to = from + new Vector3(1, 0, 0);
            Vector3 core = sosig.body.CoreLink!.transform!.position;
            sosig.body.Teleport(from, to);
            Vector3 moved = sosig.body.CoreLink.transform.position - core;
            After(0.7f, "teleported", () =>
            {
                Log.Info($"SosigBody.Teleport by (1, 0, 0): the core moved by {moved} at once, {sosig.body.CoreLink.transform.position - core} a little later");
                int before = sosig.brain!.behaviors!.Count;
                sosig.brain.RemoveAllBehaviors();
                Log.Info($"behaviors {before} -> {sosig.brain.behaviors.Count}");
                sosig.body.GoBallistic(0.5f);
                string down = sosig.body.BodyState.ToString();
                After(2.5f, "standing up", () =>
                {
                    string later = sosig.body.BodyState.ToString();
                    sosig.body.RecoverFromBallistic();
                    Log.Info($"GoBallistic for 0.5 s: {down}, 2.5 s later {later}, told to recover {sosig.body.BodyState}; behaviors {sosig.brain.behaviors.Count}");
                    sosig.DestroySosig(true, true);
                });
            });
        });
    }

    static void Dead()
    {
        Sosig sosig = Dummy(-1.5f);
        After(0.5f, "killing it", () =>
        {
            string whole = State(sosig);
            sosig.body!.NeckBreak();
            string broken = State(sosig);
            if (!sosig.Dead) sosig.body.Die(default(DamageSummary));
            string dead = State(sosig);
            After(1, "reviving it", () =>
            {
                sosig.body.Revive();
                string revived = State(sosig);
                After(2, "revived", () =>
                {
                    Log.Info($"alive: {whole}; NeckBreak: {broken}; Die: {dead}; Revive: {revived}; 2 s later: {State(sosig)}, {sosig.brain!.behaviors!.Count} behaviors");
                    check("Revive brings it back", !sosig.Dead);
                    sosig.DestroySosig(true, true);
                });
            });
        });
    }

    static void Numbers()
    {
        foreach (string name in new[] { "Round_545x39mm_FMJ_7N6_PS", "Round_9x19mm_JHP_HST124_PlusP" })
        {
            ItemRoundDef? r = GameItems.Find(name)?.GetProperty<ItemRoundDef>();
            Log.Info($"{name}: BaseProjectileVelocity {r?.BaseProjectileVelocity}, RecoilMultiplier {r?.RecoilMultiplier}, bullet {r?.ProjectileDef?.name}");
        }
        foreach (SosigStatsProfile p in GameContent.All<SosigStatsProfile>().Take(12))
            Log.Info($"stats {p.name}: resistance {p.DamageResistance}, threshold {p.DamageThreshold}");
        if (MuzzleFlashManager.I is { } flashes)
        {
            BoolTimer timer = flashes.muzzleConfetti;
            bool was = timer.Value;
            timer.Set(0.5f);
            flashes.muzzleConfetti = timer;
            check($"a BoolTimer: {was}, set {flashes.muzzleConfetti.Value}", !was && flashes.muzzleConfetti.Value);
            After(1, "the timer", () => check("and over by itself", !flashes.muzzleConfetti.Value));
        }
    }

    static void Pausing()
    {
        int paused = 0, unpaused = 0;
        GameListener a = Pause.ListenGamePaused(() => paused++), b = Pause.ListenGameUnpaused(() => unpaused++);
        float time = UnityEngine.Time.timeScale;
        Pause.PauseGame();
        Pause.PauseGame();
        bool twice = Pause.IsPaused;
        float stopped = UnityEngine.Time.timeScale;
        Pause.UnpauseGame();
        bool once = Pause.IsPaused;
        Pause.UnpauseGame();
        Log.Info($"paused twice {twice}, time {time} -> {stopped}; undone once {once}, twice {Pause.IsPaused}, time {UnityEngine.Time.timeScale}; heard {paused} and {unpaused}");
        check("pausing counts", twice && once && !Pause.IsPaused);
        if (Pause.IsPaused) Pause.ForceUnpauseGame();
        a.Stop();
        b.Stop();
    }

    static void ClearUp()
    {
        SerializableObjectRoot[] Things() => GameObjects.All<SerializableObjectRoot>();
        ItemDef knife = GameItems.Find("PocketKnife")!;
        UnityEngine.GameObject loose = Keep(GameItems.SpawnInFront(knife, 1)!), magazine = Keep(GameItems.SpawnInFront(GameItems.Find("AK74Magazine_545x39_Molot10rd")!, 1.3f)!);
        After(0.5f, "clearing", () =>
        {
            string Left() => $"{Things().Length} things, knife {loose.IsAlive()}, empty magazine {magazine.IsAlive()}";
            string before = Left();
            Items.ClearUnequippedEmptyRoundContainers();
            After(0.3f, "clearing more", () =>
            {
                string mags = Left();
                Items.ClearUnequippedItems();
                After(0.3f, "cleared", () =>
                {
                    Log.Info($"before: {before}; ClearUnequippedEmptyRoundContainers: {mags}; ClearUnequippedItems: {Left()}");
                    check("both gone", !loose.IsAlive() && !magazine.IsAlive());
                    if (loose.IsAlive()) UnityEngine.Object.Destroy(loose);
                    if (magazine.IsAlive()) UnityEngine.Object.Destroy(magazine);
                });
            });
        });
    }
}
