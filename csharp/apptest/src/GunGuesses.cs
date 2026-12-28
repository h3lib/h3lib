using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.AI;
using H3Game.Footlong.Ballistics;
using H3Game.Footlong.Ballistics.Content;
using H3Game.Footlong.Content;
using H3Game.Footlong.Damage;
using H3Game.Footlong.FirearmModules;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// A third batch of what the guide only guessed: changing rounds, real bullets into a Sosig, its behaviors and wounds,
// and what a gun lets you change.
static class GunGuesses
{
    static Action<string, bool> check = null!;
    static int hits, hooked;

    static unsafe delegate* unmanaged<nint, nint, long, nint, void> frame;
    static readonly List<string> events = [];
    static bool watching;

    public static unsafe void Listen()
    {
        Hook.Before(SosigLink.Methods.OnHit, (SosigLink link) => { hooked++; });
        if (Pc.Is) return;   // only for more in the log
        Hook.Install(FootlongBallisticsManager.GameClass.Method("HandleFrame", "Unity.Collections.NativeArray<Unity.Collections.NativeArray<Footlong.Ballistics.ProjectileEvent>>"),
            (delegate* unmanaged<nint, nint, long, nint, void>)&Frame, o => frame = (delegate* unmanaged<nint, nint, long, nint, void>)o);
    }

    // The bullet events of a frame: a NativeArray of NativeArrays, each a pointer, a length and what made it.
    [UnmanagedCallersOnly]
    static unsafe void Frame(nint self, nint lists, long length, nint method)
    {
        try
        {
            for (int i = 0; watching && i < (int)length; i++)
            {
                nint list = *(nint*)(lists + i * 16);
                int count = *(int*)(lists + i * 16 + 8);
                for (int k = 0; k < count && events.Count < 12; k++)
                {
                    ref ProjectileEvent e = ref ((ProjectileEvent*)list)[k];
                    string? hit = e.Type is ProjectileEventType.Start or ProjectileEventType.Move ? null : e.Hit.collider?.name;
                    events.Add($"{e.Type} {hit} at {e.Hit.m_Point}, {e.Velocity.magnitude:0} m/s");
                }
            }
        }
        catch (Exception x)
        {
            watching = false;
            Log.Error("bullet events", x);
        }
        frame(self, lists, length, method);
    }

    public static void Bullets(Action<string, bool> c)
    {
        check = c;
        Part("bullets", Bullets);
    }

    public static void Run(Action<string, bool> c)
    {
        check = c;
        Part("magazines and modes", Magazines);
        Part("bullets", Bullets);
        GameLoop.After(7, () => Part("behaviors", Behaviors));
        GameLoop.After(9, () => Part("wounds", Wounds));
        Part("around the head", Head);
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

    static Sosig Guard(float side) =>
        Keep(GameSosigs.Spawn(GameSosigs.Find("SProfile_SoSecGuard_T1")!, GamePlayer.Position + new Vector3(side, 0.2f, 1.5f), AIManager_Team.Friendly, loot: false)!);

    static void Magazines()
    {
        ItemDef ak = Keep(GameItems.Find("AK74")!);
        UnityEngine.GameObject made = Keep(GameItems.SpawnInFront(ak, 1)!);
        FirearmBase gun = Keep(made.GetComponentInChildren<FirearmBase>()!);
        Magazine mag = Keep(GameGuns.AddMagazine(gun)!);
        MagazineWell well = Keep(gun.GetMagazineWell(0)!);
        int told = 0;
        GameListener content = well.ListenOnMagazineRoundContentChanged(_ => told++);
        bool usual = mag.LoadWithDefaultRound(ak);
        Log.Info($"LoadWithDefaultRound of the gun: {usual}, {mag.RoundCount()} rounds; told {told} times");
        check("LoadWithDefaultRound fills it", usual && mag.RoundCount() == 10);

        foreach (FireMode mode in Enum.GetValues<FireMode>())
        {
            gun.SetFiringMode((FireControlGroup_SelectorPositionType)mode);
            Log.Info($"SetFiringMode {mode}: {gun.GetFiringMode()}");
        }
        gun.SetFiringMode(FireControlGroup_SelectorPositionType.SemiAuto);

        bool outside = well.RemoveMagazine(false, false, false);
        bool gone = well.CurrentMagazine == null;
        After(0.6f, "a magazine again", () =>
        {
            mag.transform!.SetPositionAndRotation(well.transform!.position, well.transform.rotation);
            bool back = well.TryInsertMagazine(mag, 1, true);
            if (!well.HasLockedMagazine) well.LockMagazine(true);
            bool there = well.CurrentMagazine == mag, locked = well.HasLockedMagazine;
            bool locks = locked || well.LockMagazine(true);
            Log.Info($"RemoveMagazine {outside}, gone {gone}; TryInsertMagazine {back}, there {there}, locked {locked}; LockMagazine {locks}, locked {well.HasLockedMagazine}");
            check("a magazine out and in again", gone && there && well.HasLockedMagazine);
        });
        After(1, "end of magazines", () =>
        {
            content.Stop();
            UnityEngine.Object.Destroy(mag.gameObject);
            UnityEngine.Object.Destroy(made);
        });
    }

    public static void Bullets()
    {
        Sosig sosig = Guard(1.5f);
        UnityEngine.GameObject made = Keep(GameItems.SpawnInFront(GameItems.Find("AK74")!, 1)!);
        FirearmBase gun = Keep(made.GetComponentInChildren<FirearmBase>()!);
        GameGuns.AddMagazine(gun);
        made.GetComponent<UnityEngine.Rigidbody>()!.isKinematic = true;
        ItemRoundDef round = Keep(GameItems.Of(made)!.GetProperty<ItemFirearmDef>()!.DefaultRounds![0]!.GetProperty<ItemRoundDef>()!);
        float speed = round.BaseProjectileVelocity;
        int bullets = round.NumProjectiles;

        // Puts the gun in front of its chest and fires. Then: the chest's Integrity lost and the hits.
        // Again if it missed, as the Sosig sways: a miss says nothing about the bullet.
        void Shoot(string what, Action<float, int> then, int tries = 3)
        {
            After(0.15f, what, () =>
            {
                SosigLink core = sosig.body!.links![1]!;   // below the chest, where there may be armour
                Vector3 chest = core.transform!.position;
                made.transform!.rotation = new Quaternion(0, 1, 0, 0);   // it faces +z, and there may be a backpack on its back
                UnityEngine.Transform muzzle = gun.GetBarrel(0)!.muzzle!;
                Vector3 along = muzzle.forward;
                made.transform.position += chest - along * 0.7f - muzzle.position;
                Log.Info($"muzzle at {muzzle.position}, pointing {along}, chest at {chest}, in the way: {GameWorld.Ray(muzzle.position, along, 2)?.Object.name}");
                GameGuns.FillUp(gun);   // aimed only now: a gun nobody holds drifts, also a kinematic one
                float Whole() => sosig.body.links!.Sum(l => l!.Integrity) + sosig.body.mustard;
                float before = Whole();
                hits = hooked = 0;
                events.Clear();
                watching = true;
                Barrel barrel = gun.GetBarrel(0)!;
                string loaded = $"loaded {GameGuns.IsLoaded(gun)}, bolt {gun.GetCyclicBolt(0)?.PosNrm:0.00}, {GameGuns.Rounds(gun)} rounds";
                gun.Fire(barrel.chamber, barrel);
                After(0.4f, what, () =>
                {
                    Log.Info($"{what} ({loaded}, then {GameGuns.Rounds(gun)}): {hits} hits, {hooked} at the hook; that link {core.Integrity:0.0}, mustard {sosig.body.mustard:0.0}, dead {sosig.Dead}, lost {before - Whole():0.0} together");
                    watching = false;
                    Log.Info($"its events: {string.Join("; ", events)}");
                    if (hits == 0 && tries > 1) Shoot(what, then, tries - 1);
                    else then(before - Whole(), hits);
                });
            });
        }

        After(0.6f, "first shot", () =>
        {
            sosig.brain!.RemoveAllBehaviors();
            GameListener shield = Sosig.ListenModifyDamageResistGlobal(d => { hits++; d.Value.summary.amount = 0; d.Value.ignored = true; });
            Shoot("a bullet with the shield", (shielded, shieldHits) =>
            {
                shield.Stop();
                GameListener count = Sosig.ListenModifyDamageResistGlobal(_ => hits++);
                Shoot("a normal bullet", (normal, normalHits) =>
                {
                    round.BaseProjectileVelocity = speed * 0.2f;
                    Shoot("a fifth of the speed", (slow, slowHits) =>
                    {
                        round.BaseProjectileVelocity = speed;
                        round.NumProjectiles = 5;
                        Shoot("five bullets", (five, _) =>
                        {
                            round.NumProjectiles = bullets;
                            count.Stop();
                            check($"the shield stops bullets: {shieldHits} hits, lost {shielded:0.0}", shieldHits > 0 && shielded == 0);
                            check($"BaseProjectileVelocity: slow {slow:0.0}, normal {normal:0.0}", slowHits > 0 && normal > slow);
                            check($"NumProjectiles: five do {five:0.0}, one {normal:0.0}", five > normal * 2);
                            check("the round is as it was", round.BaseProjectileVelocity == speed && round.NumProjectiles == bullets);
                            sosig.DestroySosig(true, true);
                            UnityEngine.Object.Destroy(gun.GetMagazineWell(0)?.CurrentMagazine?.gameObject);
                            UnityEngine.Object.Destroy(made);
                        });
                    });
                });
            });
        });
    }

    static void Behaviors()
    {
        Sosig sosig = Guard(-1.5f);
        After(0.6f, "a behavior", () =>
        {
            SosigBrain brain = sosig.brain!;
            string Names() => string.Join(", ", brain.behaviors!.Select(b => b?.name));
            string all = Names();
            SosigBehavior first = Keep(brain.behaviors![0]!);
            brain.RemoveBehavior(first);
            string less = Names();
            SosigBehavior? added = brain.AddBehavior(first);
            Log.Info($"behaviors: {all}; without the first: {less}; added again: {Names()}, the same object {added == first}");
            check("RemoveBehavior and AddBehavior", less != all && added != null && brain.behaviors.Any(b => b == added));
            Log.Info($"tickRate {brain.tickRate}, priorityTickRate {brain.priorityTickRate}, entityThinkRate {brain.entityThinkRate}; normal speed {sosig.locomotor!.normalSpeed}, running {sosig.locomotor.Running}, walking {sosig.locomotor.Walking}");
            sosig.DestroySosig(true, true);
        });
    }

    static void Wounds()
    {
        Sosig sosig = Guard(1.5f), broken = Guard(-1.5f);
        After(0.6f, "wounds", () =>
        {
            SosigBody body = sosig.body!;
            broken.body!.BreakBack();
            Log.Info($"BreakBack: {broken.body.BodyState}, dead {broken.Dead}");
            string Links() => string.Join(", ", body.links!.Select(l => $"{l?.name} {l?.Integrity:0}"));
            SosigLink last = Keep(body.links![body.links.Length - 1]!);
            Log.Info($"links: {Links()}");
            body.SeverLink(last, default(DamageSummary));
            string cut = $"{body.BodyState}, bleeding {body.bleedRate:0.0}, dead {sosig.Dead}";
            After(0.5f, "mending", () =>
            {
                float lost = body.mustard;
                body.UnSeverLink(last);
                Log.Info($"SeverLink of {last.name}: {cut}, mustard {lost:0.0} half a second later; UnSeverLink: {body.BodyState}, bleeding {body.bleedRate:0.0}, dead {sosig.Dead}");
                body.mustard = 0;
                After(0.7f, "without mustard", () =>
                {
                    Log.Info($"mustard set to 0: {body.mustard:0.0}, dead {sosig.Dead}; the broken back a while later: {broken.body.BodyState}, dead {broken.Dead}");
                    sosig.DestroySosig(true, true);
                    broken.DestroySosig(true, true);
                });
            });
        });
    }

    static void Head()
    {
        Player player = Player.I!;
        Vector3 head = GamePlayer.Head!.position, below = head - new Vector3(0, 10, 0);
        Vector3 free = player.GetUnoccludedPosition(below, 0.05f);
        Log.Info($"GetUnoccludedPosition 10 m below the head: {head - free} below it; mouth {head - player.Mouth!.position} below the head; area {player.currentArea?.name}");
        check("GetUnoccludedPosition stops at the floor", head.y - free.y < 3);
    }
}
