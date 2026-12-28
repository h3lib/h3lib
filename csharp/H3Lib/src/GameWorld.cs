using System;
using System.Collections.Generic;
using System.Linq;
using H3Game.Footlong;
using H3Game.Footlong.AI;
using H3Game.Footlong.Content;
using H3Game.UnityEngine;
using H3Game.UnityEngine.AI;
using H3Lib.Unity;
using DamageSummary = H3Game.Footlong.Damage.DamageSummary;

namespace H3Lib;

// The world around the player.
//
//   WorldHit? seen = GameWorld.LookingAt();          // or PointingAt(ControllerHand.Right)
//   if (seen?.Sosig is { } sosig) ...
//   GameWorld.SlowMotion(0.3f, 5);
//   GameWorld.GravityScale = 0.17f;                  // the moon; from OnLoad too
//   GameWorld.LoadScene(GameWorld.FindScene("Hub")!);
//
// Except for GravityScale, on Unity's thread only.
public static class GameWorld
{
    // --- looking and pointing ----------------------------------------------------------------------

    // Everything but Unity's own "Ignore Raycast" layer. Triggers, which can't be touched, don't count.
    const int Layers = ~(1 << 2);

    // The first thing in the middle of the player's view. Null for nothing within that many metres.
    public static WorldHit? LookingAt(float within = 100) =>
        Player.I?.Head is { } head ? Ray(head.position, head.forward, within) : null;

    // The first thing straight ahead of that hand.
    public static WorldHit? PointingAt(ControllerHand hand, float within = 100) =>
        GamePlayer.Hand(hand) is { } from ? Ray(from.position, from.forward, within) : null;

    // Goes through the player's own body and what they hold.
    public static WorldHit? Ray(Vector3 from, Vector3 direction, float within = 100)
    {
        var hits = Physics.RaycastAll(from, direction, within, Layers, QueryTriggerInteraction.Ignore);
        if (hits == null) return null;
        List<Transform> own = Own();
        foreach (RaycastHit hit in hits.OrderBy(h => h.m_Distance))
        {
            RaycastHit h = hit;
            if (h.collider is not { } collider) continue;
            Transform at = collider.transform!;
            if (own.Exists(o => at.IsChildOf(o))) continue;
            return new WorldHit(collider.gameObject!, h.m_Point, h.m_Normal, h.m_Distance);
        }
        return null;
    }

    static List<Transform> Own()
    {
        var own = new List<Transform>();
        void Add(Component? c)
        {
            if (c != null && c.IsAlive() && c.transform is { } t) own.Add(t);
        }
        if (Player.I is not { } player) return own;
        Add(player);
        Add(player.CharacterController);
        foreach (InteractionHand? hand in new[] { player.LeftInteractionHand, player.RightInteractionHand })
        {
            if (hand == null) continue;
            Add(hand);
            Add(hand.collider);
            Interactable? held = hand.HoldingInteractable;
            Add(held);
            Add(held?.Root);
        }
        return own;
    }

    // --- nearby ------------------------------------------------------------------------------------

    // The solid objects that touch a ball around that point, nearest first, the player's own too. One thing is
    // often made of several objects.
    public static List<GameObject> Near(Vector3 point, float radius) =>
        Nearest(point, Touching(point, radius).Select(c => c.gameObject), o => o.transform!);

    // Those of a kind: Near<FirearmBase>(GamePlayer.Position, 3). Each one once.
    public static List<T> Near<T>(Vector3 point, float radius) where T : Component, IWrapper<T> =>
        Nearest(point, Touching(point, radius).Select(c => c.GetComponentInParent<T>(true)), c => c.transform!);

    static IEnumerable<Collider> Touching(Vector3 point, float radius) =>
        Physics.OverlapSphere(point, radius, Layers, QueryTriggerInteraction.Ignore)?.Where(c => c != null).Select(c => c!) ?? [];

    static List<T> Nearest<T>(Vector3 point, IEnumerable<T?> found, Func<T, Transform> at) where T : Il2CppObject
    {
        var seen = new HashSet<nint>();
        return [.. found.Where(f => f != null && seen.Add(f.Ptr)).Select(f => f!).OrderBy(f => (at(f).position - point).magnitude)];
    }

    // The nearest place to stand, from where Sosigs can walk. Null if there is none within that many metres, or
    // if the scene has no map of walkable ground.
    public static Vector3? StandingPlace(Vector3 near, float within = 2)
    {
        NavMeshHit hit = default;
        const int allAreas = -1;
        return NavMesh.SamplePosition(near, ref hit, within, allAreas) ? hit.m_Position : null;
    }

    // Whether that is such a place itself, give or take a hand's width.
    public static bool CanStand(Vector3 position) =>
        StandingPlace(position, 0.3f) is { } p && MathF.Abs(p.x - position.x) < 0.1f && MathF.Abs(p.z - position.z) < 0.1f;

    // --- gravity -----------------------------------------------------------------------------------

    static readonly object adding = new();
    static volatile float gravityScale = 1;
    static bool watching;
    static GcHandle? gravity;
    static GameListener? gravityListener;

    // For the player and for things: 1 is the game's own, 0 none, below 0 is up. Stays in the next scenes; set
    // it to 1 to go back. Takes effect in the next frame. Other mods and the game's own effects still count too.
    public static float GravityScale
    {
        get => gravityScale;
        set
        {
            if (!float.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
            gravityScale = value;
            lock (adding)
            {
                if (watching || value == 1) return;
                watching = true;
            }
            GameLoop.EveryFrame(() =>
            {
                Gravity? now = Gravity.I;
                if (now == null || gravity?.Target == now.Ptr) return;
                // The game has a new one after loading a scene.
                gravityListener?.Stop();
                gravity?.Dispose();
                gravity = GcHandle.Weak(now);
                gravityListener = now.ListenModifyAllGravity(g => g.Value *= gravityScale);
            });
        }
    }

    // --- time --------------------------------------------------------------------------------------

    // The game adds up slow motion by name, so each mod has its own.
    static readonly string slowName = "H3Lib " + Guid.NewGuid();
    static int? slowId;

    // How fast time goes now, all slow motion together. 1 is normal.
    public static float TimeScale => TimeManager.GameTimeScale;

    // The game's own slow motion: 0.3 is about a third of the speed. The seconds are real ones. The player walks
    // at their normal speed unless slowPlayer. Calling it again replaces the last one.
    public static void SlowMotion(float speed, float seconds, bool slowPlayer = false)
    {
        if (speed is not (> 0 and <= 1)) throw new ArgumentOutOfRangeException(nameof(speed), "above 0, up to 1");
        if (TimeManager.I is not { } time) return;
        StopSlowMotion();
        float ease = MathF.Min(0.25f, seconds / 4);
        int before = time.slowdowns?.Count ?? 0;
        time.StartSlowdown(speed, seconds, ease, ease, slowPlayer, slowName);
        if (time.slowdowns is { } all && all.Count > before) slowId = all[all.Count - 1].mergeID;
    }

    // Ends yours early. The game's own and other mods' go on.
    public static void StopSlowMotion()
    {
        if (slowId is not { } id || TimeManager.I?.slowdowns is not { } all) return;
        for (int i = all.Count - 1; i >= 0; i--)
            if (all[i].mergeID == id) all.RemoveAt(i);
    }

    // --- scenes ------------------------------------------------------------------------------------

    // By the name players see, the game's own or its id. Capitals don't matter. GameContent.All<SceneDef>() has all.
    public static SceneDef? FindScene(string name)
    {
        List<SceneDef> all = GameContent.All<SceneDef>();
        bool Is(string? s) => string.Equals(s, name, StringComparison.OrdinalIgnoreCase);
        return all.Find(s => Is(s.Name)) ?? all.Find(s => Is(s.name)) ?? all.Find(s => Is(s.RefId.RefId));
    }

    // Goes to another scene, as the game does it: with its loading screen, in the background. keepItems takes along what
    // the player wears and has on the sling, also from the hub into the sandbox, where the game itself doesn't let it.
    // Without it, the player gets the usual gear of that place; the hub gives back what they had there. The Facility
    // needs a run first: see StartFacility. False if the game is already loading one. GameLoop.WhenSceneChanges tells
    // when you are there.
    public static bool LoadScene(SceneDef scene, bool keepItems = true, bool keepHealth = false)
    {
        ArgumentNullException.ThrowIfNull(scene);   // the game would do nothing, without a word
        if (FLSceneManager.IsLoadingNewScene) return false;
        FLSceneManager.SceneTransitionAsync(scene, keepItems, keepHealth);
        return true;
    }

    // Starts a Facility run as free play does: one level, which earns nothing and isn't saved. The scene alone would
    // be empty. What you leave out is the game's choice: the level and weather by chance, the seed (the same one makes the same
    // rooms) a new one, and the first loadout. GameContent.All<FacilityLevel>() and so on list what there is.
    // Untested: whether a campaign run the player had going survives this. False if the game is already loading a scene.
    // The rooms take a while: wait until Facility.I?.State is Facility_GameState.Playing.
    public static bool StartFacility(FacilityLevel? level = null, int? seed = null, FacilityLoadout? loadout = null, FacilityWeatherDef? weather = null)
    {
        if (FLSceneManager.IsLoadingNewScene) return false;
        FacilityGameMode mode = GameContent.All<FacilityGameMode>().Find(m => m.name == "FGM_FreePlay") ?? throw new MissingMemberException("the game has no free play");
        var run = new FacilityRun_Config(FacilityRun_Config.GameClass.New());
        FacilityRun_Config.GameClass.Method(".ctor").Invoke(run);
        run.mode = GameRef<FacilityGameMode>.To(mode.RefId.RefId);
        run.randomizeSeed = seed == null;
        run.seed = seed ?? 0;
        run.randomizeSingleLevel = level == null;
        if (level != null) run.singleLevel = GameRef<FacilityLevel>.To(level.RefId.RefId);
        if (loadout != null) run.loadout = GameRef<FacilityLoadout>.To(loadout.RefId.RefId);
        else if (mode.GetLoadouts() is { Count: > 0 } usual) run.loadout = usual[0];
        run.randomizeWeather = weather == null;
        if (weather != null) run.weather = GameRef<FacilityWeatherDef>.To(weather.RefId.RefId);
        Facility.StartRun(run);
        return LoadScene(GameContent.Find<SceneDef>("extref://footlong.base/SceneDef_Facility")!);
    }

    // --- damage ------------------------------------------------------------------------------------

    static ItemDef? usualGrenade;

    // Sets off a grenade there, a tenth of a second later: one of the game's (GameItems.With<ItemExplosiveDef>()),
    // or a usual one that does damage. It hurts Sosigs and the player as always. The first time takes a moment.
    public static void Explode(Vector3 position, ItemDef? grenade = null)
    {
        GameObject? thing = null;
        if (grenade != null)
        {
            thing = GameItems.Spawn(grenade, position);
            if (thing != null && Fuse(thing) == null)
            {
                H3Game.UnityEngine.Object.Destroy(thing);
                throw new ArgumentException($"{grenade.name} is not a grenade", nameof(grenade));
            }
        }
        else if (usualGrenade != null) thing = GameItems.Spawn(usualGrenade, position);
        else
        {
            const TagExplosiveFunction damage = TagExplosiveFunction.Damage | TagExplosiveFunction.Fragmenting | TagExplosiveFunction.Overpressure;
            foreach (ItemDef item in GameItems.With<ItemExplosiveDef>().Where(i => (i.GetProperty<ItemExplosiveDef>()!.Function & damage) != 0).OrderBy(i => i.name, StringComparer.Ordinal).ToList())
            {
                thing = GameItems.Spawn(item, position);
                if (thing == null) continue;
                if (thing.GetComponentInChildren<HandGrenade>() != null)
                {
                    usualGrenade = item;
                    break;
                }
                H3Game.UnityEngine.Object.Destroy(thing);
                thing = null;
            }
        }
        if (thing == null)
        {
            Log.Warn("GameWorld.Explode: the game gave no grenade");
            return;
        }
        // It loads its explosion when it starts, in the next frame.
        GcHandle spawned = GcHandle.Weak(thing);
        GameLoop.After(0.1f, () =>
        {
            GameObject? now = GameObject.From(spawned.Target);
            spawned.Dispose();
            if (now == null || now.m_CachedPtr == 0) return;   // the scene changed
            now.transform!.position = position;
            Fuse(now)?.Invoke();
            // Does nothing if the game has done it.
            H3Game.UnityEngine.Object.Destroy(now);
        });
    }

    static Action? Fuse(GameObject thing)
    {
        if (thing.GetComponentInChildren<HandGrenade>() is { } hand) return hand.Explode;
        if (thing.GetComponentInChildren<TechGrenade>() is { } tech) return tech.Explode;
        return null;
    }

    // Hits a Sosig's body as the pressure of an explosion does, with the game's own sums for its toughness.
    public static void Hurt(Sosig sosig, float amount)
    {
        if (sosig.body?.CoreLink is not { } link) return;
        DamageSummary damage = default;
        damage.amount = amount;
        damage.position = link.transform!.position;
        damage.normal = Vector3.up;
        damage.direction = -Vector3.up;
        link.ShockwaveHit(damage);
    }
}

// What GameWorld.LookingAt and so on found. Object is the part that was hit, Point where, and Normal points
// straight away from its surface.
public sealed record WorldHit(GameObject Object, Vector3 Point, Vector3 Normal, float Distance)
{
    // The item or Sosig that the object is a part of. Null for scenery.
    public ItemDef? Item => GameItems.Of(Object);
    public Sosig? Sosig => Object.GetComponentInParent<SosigLink>(true)?.body?.sosig;
}
