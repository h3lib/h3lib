using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.AI;
using H3Game.Footlong.Content;
using H3Game.Footlong.Serialization;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// GameWorld. Explosions and hurting a Sosig can count for the player's saved work orders, so they are only
// tried with "damage=on" in apptest.cfg. Loading a scene isn't tried: the other tests need this one.
static class WorldTests
{
    static string Tell(WorldHit? hit) =>
        hit == null ? "nothing" : $"{hit.Object.name} (layer {hit.Object.layer}) at {hit.Point}, {hit.Distance:0.00} m, normal {hit.Normal}, item {hit.Item?.name ?? "none"}, Sosig {hit.Sosig?.name ?? "none"}";

    public static void Run(Action<string, bool> check)
    {
        Looking(check);
        Things(check);
        Standing(check);
        SceneDef? hub = GameWorld.FindScene("hub");
        check($"scene {hub?.Name}", hub?.Name == "Hub" && GameWorld.FindScene(hub.RefId.RefId!) == hub && GameWorld.FindScene("nowhere") == null);
        Gravity(check);
        // After the Sosig and button tests, which count frames and seconds.
        GameLoop.After(3, () => Slow(check));
        Log.Info($"explosives: {string.Join(", ", GameItems.With<ItemExplosiveDef>().Select(i => $"{i.name} = {i.GetProperty<ItemExplosiveDef>()!.FuseType}/{i.GetProperty<ItemExplosiveDef>()!.Function}"))}");
        if (PlayerTests.Damage) GameLoop.After(4.5f, () => Damage(check));
        else Log.Info("explosions and hurting a Sosig not tried: they can count for the player's work orders (apptest.cfg damage=on)");
    }

    static void Looking(Action<string, bool> check)
    {
        Player player = Player.I!;
        Vector3 head = GamePlayer.Head!.position;
        Log.Info($"looking at {Tell(GameWorld.LookingAt())}; the game's own: {player._objLookedAt?.name}, layers {player._lookAtLayers.m_Mask:x}");
        foreach (ControllerHand hand in Enum.GetValues<ControllerHand>())
        {
            InteractionHand h = player.GetInteractionHand((Input_XRHand)hand)!;
            Log.Info($"{hand} hand points at {Tell(GameWorld.PointingAt(hand))}; its forward {GamePlayer.Hand(hand)!.forward}, controller {h.controllerRefTransform?.forward}, controller tip {h.controllerRefTransformTip?.forward}");
        }
        // Straight down from the eyes, through the player's own body.
        WorldHit? down = GameWorld.Ray(head, -Vector3.up);
        check($"below the player: {Tell(down)}", down != null && MathF.Abs(down.Point.y - GamePlayer.Position.y) < 0.3f && MathF.Abs(down.Distance - (head.y - down.Point.y)) < 0.01f && down.Normal.y > 0.7f);
        check("nothing far up in the air", GameWorld.Ray(head + Vector3.up * 500, Vector3.up) == null);
        check("nothing within a centimetre", GameWorld.Ray(head + Vector3.up * 500, -Vector3.up, 0.01f) == null);
    }

    // A gun high up in the air, where there is nothing else.
    static void Things(Action<string, bool> check)
    {
        ItemDef ak = GameItems.Find("AK74")!;
        Vector3 at = GamePlayer.Position + Vector3.up * 200;
        UnityEngine.GameObject gun = GameItems.Spawn(ak, at)!;
        UnityEngine.Physics.SyncTransforms();
        List<UnityEngine.GameObject> parts = GameWorld.Near(at, 1);
        List<SerializableObjectRoot> roots = GameWorld.Near<SerializableObjectRoot>(at, 1);
        check($"near the gun: {string.Join(", ", parts.Select(p => p.name))}", parts.Count > 0 && parts.All(p => GameItems.Of(p) == ak));
        check($"things of a kind near it: {string.Join(", ", roots.Select(r => r.name))}, guns {GameWorld.Near<FirearmBase>(at, 1).Count}",
            roots.Count > 0 && roots.Select(r => r.Ptr).Distinct().Count() == roots.Count && GameWorld.Near<FirearmBase>(at, 1).Count == 1);
        check("nothing further on", GameWorld.Near(at + Vector3.up * 10, 1).Count == 0);
        if (parts.Count > 0)
        {
            Vector3 middle = parts[0].GetComponent<UnityEngine.Collider>()!.bounds.center;
            WorldHit? hit = GameWorld.Ray(middle + Vector3.up * 2, -Vector3.up, 5);
            check($"from above it: {Tell(hit)}", hit?.Item == ak && hit.Sosig == null);
        }
        UnityEngine.Object.Destroy(gun);

        Sosig? sosig = GameSosigs.All.FirstOrDefault(s => s.Alive && s.gameObject!.activeInHierarchy);
        if (sosig?.body?.CoreLink?.transform is not { } core) return;
        Vector3 to = core.position;
        check($"parts of {sosig.name} near its middle: {GameWorld.Near<SosigLink>(to, 0.3f).Count}", GameWorld.Near<SosigLink>(to, 0.3f).Any(l => l.body?.sosig == sosig));
        Log.Info($"towards {sosig.name} from its front: {Tell(GameWorld.Ray(to + core.forward, -core.forward, 2))}; from above: {Tell(GameWorld.Ray(to + Vector3.up * 1.5f, -Vector3.up, 2))}");
    }

    static void Standing(Action<string, bool> check)
    {
        Vector3 at = GamePlayer.Position;
        Vector3? place = GameWorld.StandingPlace(at);
        Log.Info($"near the player at {at} one can stand at {place?.ToString() ?? "no place"}; right here: {GameWorld.CanStand(at)}; within 20 m: {GameWorld.StandingPlace(at, 20)?.ToString() ?? "no place"}");
        if (GameWorld.StandingPlace(at, 20) is { } p) check($"one can stand at {p}", GameWorld.CanStand(p) && !GameWorld.CanStand(p + Vector3.up * 5));
        else Log.Warn("this scene has no walkable ground near the player");
        check("not in the air", GameWorld.StandingPlace(at + Vector3.up * 200) == null && !GameWorld.CanStand(at + Vector3.up * 200));
    }

    static void Gravity(Action<string, bool> check)
    {
        H3Game.Footlong.Gravity gravity = H3Game.Footlong.Gravity.I!;
        float player = gravity.GetPlayerGravity().y, things = gravity.GetPhysicsGravity().y, unity = UnityEngine.Physics.gravity.y;
        GameWorld.GravityScale = 0.5f;
        GameLoop.After(0.2f, () =>
        {
            float half = gravity.GetPlayerGravity().y, halfThings = gravity.GetPhysicsGravity().y, halfUnity = UnityEngine.Physics.gravity.y;
            GameWorld.GravityScale = 1;
            check($"gravity of the player {player}, half {half}, back {gravity.GetPlayerGravity().y}", MathF.Abs(half - player / 2) < 0.01f && MathF.Abs(gravity.GetPlayerGravity().y - player) < 0.01f);
            check($"gravity of things {things}, half {halfThings}, back {gravity.GetPhysicsGravity().y}", MathF.Abs(halfThings - things / 2) < 0.01f && MathF.Abs(gravity.GetPhysicsGravity().y - things) < 0.01f);
            GameLoop.After(0.2f, () => check($"what Unity uses: {unity}, half {halfUnity}, back {UnityEngine.Physics.gravity.y}", MathF.Abs(halfUnity - unity / 2) < 0.01f && MathF.Abs(UnityEngine.Physics.gravity.y - unity) < 0.01f));
        });
    }

    static void Slow(Action<string, bool> check)
    {
        float before = GameWorld.TimeScale;
        int others = TimeManager.I!.slowdowns!.Count;
        GameWorld.SlowMotion(0.9f, 30);
        GameWorld.SlowMotion(0.5f, 2);
        int ours = TimeManager.I.slowdowns.Count - others;
        // Half a second real time, by when it has eased in.
        GameLoop.After(0.3f, () =>
        {
            check($"slow motion: {before}, then {GameWorld.TimeScale} (Unity {UnityEngine.Time.timeScale}, walking {TimeManager.LocomotionTimeScale}, hands {TimeManager.InteractionTimeScale}), {ours} added",
                before == 1 && MathF.Abs(GameWorld.TimeScale - 0.5f) < 0.02f && ours == 1);
            GameWorld.StopSlowMotion();
            GameLoop.After(0.1f, () =>
            {
                check($"stopped: {GameWorld.TimeScale}", GameWorld.TimeScale == before && TimeManager.I.slowdowns.Count == others);
                float start = UnityEngine.Time.realtimeSinceStartup;
                GameWorld.SlowMotion(0.5f, 0.6f, slowPlayer: true);
                float walking = 1;
                GameTimer watch = GameLoop.Every(0.01f, () => walking = MathF.Min(walking, TimeManager.LocomotionTimeScale));
                GameTimer? ends = null;
                ends = GameLoop.Every(0.01f, () =>
                {
                    float took = UnityEngine.Time.realtimeSinceStartup - start;
                    if (TimeManager.I.slowdowns.Count > others && took < 3) return;
                    ends!.Stop();
                    watch.Stop();
                    check($"0.6 seconds of it ended after {took:0.00} real seconds; walking went down to {walking:0.00}", took is > 0.5f and < 0.9f && walking < 0.7f);
                });
            });
        });
    }

    static void Damage(Action<string, bool> check)
    {
        // So far off that nothing here notices.
        Vector3 far = GamePlayer.Position + new Vector3(1000, 300, 0);
        float health = GamePlayer.Health;
        GameWorld.Explode(far);
        List<SerializableObjectRoot> grenades = GameWorld.Near<SerializableObjectRoot>(far, 1);
        check($"a grenade: {string.Join(", ", grenades.Select(g => GameItems.Of(g.gameObject!)?.name))}", grenades.Count > 0);
        int force = 0, frags = 0;
        GameTimer watch = GameLoop.Every(0.01f, () =>
        {
            force = System.Math.Max(force, GameObjects.All<ForceExplosion>().Length);
            frags = System.Math.Max(frags, GameObjects.All<FragExplosion>().Length);
        });
        GameLoop.After(0.6f, () =>
        {
            watch.Stop();
            check($"it went off: {force} blasts, {frags} with fragments, {GameWorld.Near(far, 5).Count} objects left there; health {GamePlayer.Health}",
                force + frags > 0 && GamePlayer.Health == health && GameWorld.Near<HandGrenade>(far, 5).Count == 0);
        });

        SosigProfile profile = GameSosigs.Profiles.First(p => p.ShowInSosigSpawnGun);
        Sosig sosig = GameSosigs.Spawn(profile, GamePlayer.Position + new Vector3(1.5f, 0.2f, 1.5f), AIManager_Team.Friendly, loot: false)!;
        GcHandle.KeepForever(sosig);
        GameLoop.After(0.5f, () =>
        {
            SosigBody body = sosig.body!;
            string State() => $"mustard {body.mustard:0.0}, core {body.CoreLink!.Integrity:0.0}, stagger {body.staggerAmount:0.0}, bleeding {body.bleedRate:0.0}, {body.BodyState}, dead {sosig.Dead}";
            string whole = State();
            Log.Info($"Sosig: {whole}");
            string last = whole;
            foreach (float amount in new[] { 1f, 10f, 100f })
            {
                GameWorld.Hurt(sosig, amount);
                Log.Info($"hit with {amount}: {last = State()}");
                if (sosig.Dead) break;
            }
            check("the Sosig felt it", last != whole);
            GameLoop.After(0.5f, () => sosig.DestroySosig(true, true));
        });
    }
}
