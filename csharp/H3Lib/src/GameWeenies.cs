using System;
using System.Collections.Generic;
using System.Linq;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using H3Game.Unity.Entities;
using H3Game.UnityEngine;
using H3Lib.Unity;

namespace H3Lib;

// The game's weenies: the small drones that fly around, warn Sosigs, ram you or blow up.
//
//   GameWeenies.WhenAppears(weenie => ...);      // these two from anywhere, OnLoad included
//   GameWeenies.WhenDies(weenie => ...);
//   Weenie? w = GameWeenies.Spawn(GameWeenies.Kinds.First(), position, AIManager_Team.Hostile);
//   GameWeenies.SetSpeed(w!, 2);
//   GameWeenies.SetTeam(w!, AIManager_Team.Friendly);      // now it is on the player's side
//   GameWeenies.HelpPlayer(w!);                            // and it follows the player and heals them, or whatever its kind does
//
// The rest is for Unity's thread only. What isn't here is in Weenie itself, such as weenie.SetGuardPoint(place).
public static unsafe partial class GameWeenies
{
    // The ones that are in the scene now. Slow, so not every frame.
    public static IEnumerable<Weenie> All => GameObjects.All<Weenie>().Where(w => !w.IsDestroyed);

    // Every kind there is, as items. item.GetProperty<ItemWeenieDef>() has its class and tier.
    public static List<ItemDef> Kinds => GameItems.With<ItemWeenieDef>().ToList();

    // By its id (extref://...), the game's name for it or the one players see. Capitals don't matter.
    public static ItemDef? Find(string name) => GameItems.Find(name) is { } item && item.HasProperty<ItemWeenieDef>() ? item : null;

    // Which kind one is.
    public static ItemDef? KindOf(Weenie weenie) => weenie._weenieItemDef.Asset;

    // facing: the way it looks, such as GamePlayer.Position - position; without it, along the world's z.
    // Null for an item that isn't a weenie.
    public static Weenie? Spawn(ItemDef kind, Vector3 position, AIManager_Team team, Vector3? facing = null)
    {
        if (!kind.HasProperty<ItemWeenieDef>()) return null;
        Weenie? made = GameItems.Spawn(kind, position, GameSosigs.Turn(facing))?.GetComponentInChildren<Weenie>(true);
        if (made != null) made.team = team;   // before its Start, which is in the next frame
        return made;
    }

    // Makes one change sides. It forgets whom it was after.
    public static void SetTeam(Weenie weenie, AIManager_Team team)
    {
        weenie.team = team;
        // The game copies the side into its AI when the weenie starts and doesn't look again, so that copy has to change too.
        Entity entity = weenie.AIEntity;
        Il2CppClass worlds = Il2CppClass.Find("Unity.Entities", "World"), managers = EntityManager.GameClass;
        nint world = worlds.Method("get_DefaultGameObjectInjectionWorld").InvokeRaw(0, null);
        if (world == 0) return;
        // Its size isn't EntityManager's here: in RETUBED it has one field more.
        uint align;
        int length = Il2Cpp.Api.class_value_size(managers.Ptr, &align);
        nint* copy = stackalloc nint[(length + sizeof(nint) - 1) / sizeof(nint)];
        nint self = (nint)copy;
        Buffer.MemoryCopy(Il2Cpp.Unbox(worlds.Method("get_EntityManager").InvokeRaw(world, null)), copy, length, length);
        if (!Il2Cpp.Unbox<bool>(managers.Method("Exists", "Unity.Entities.Entity").Invoke(self, Arg.Of(&entity)))) return;   // it hasn't started
        int type = *(int*)Il2Cpp.Unbox(Il2CppClass.Find("Unity.Entities", "TypeManager").Method("GetTypeIndex", "System.Type").Invoke(0, H3Game.Footlong.AI.AITeam.GameClass.TypeObject));
        if (!Il2Cpp.Unbox<bool>(managers.Method("HasComponentRaw", "Unity.Entities.Entity", "Unity.Entities.TypeIndex").Invoke(self, Arg.Of(&entity), Arg.Of(&type))))
            throw new InvalidOperationException("this weenie has no side in the game's AI");
        if (Il2Cpp.Unbox<bool>(Il2CppClass.Find("Unity.Entities", "TypeIndex").Method("get_IsSharedComponentType").Invoke((nint)(&type))))
            throw new InvalidOperationException("the game's AI shares the side between creatures, so it can't be changed for one");
        int side = (int)team, size = sizeof(int);
        managers.Method("SetComponentDataRaw", "Unity.Entities.Entity", "Unity.Entities.TypeIndex", "System.Void*", "System.Int32")
            .Invoke(self, Arg.Of(&entity), Arg.Of(&type), (nint)(&side), Arg.Of(&size));
        weenie._mainThreat = default;
        // A healer and the like would go on helping the ones it helped before.
        weenie._protectedSosig = null;
        weenie.GetComponentInChildren<WeenieModuleBuffing>(true)?.ClearBuffs();
    }

    // How much damage it takes before it is destroyed. The damage it already has stays.
    public static void SetHealth(Weenie weenie, float health) => weenie._health = health;

    // 2 is twice as fast as the game made it, 1 is normal again. For flying, following, ramming, fleeing and turning.
    public static void SetSpeed(Weenie weenie, float times)
    {
        Weenie? normal = KindOf(weenie) is { } kind ? GameItems.Prefab(kind)?.GetComponentInChildren<Weenie>(true) : null;
        if (normal == null) throw new InvalidOperationException($"no model to take the normal speed of {weenie.name} from");
        weenie._defaultSpeed = normal._defaultSpeed * times;
        weenie._maxSpeed = normal._maxSpeed * times;
        weenie._turnSpeed = normal._turnSpeed * times;
        weenie._ramSpeed = normal._ramSpeed * times;
        weenie._sosigProtectionBaseSpeed = normal._sosigProtectionBaseSpeed * times;
        weenie._sosigProtectionDistantSpeed = normal._sosigProtectionDistantSpeed * times;
        weenie._threatFollowBaseSpeed = normal._threatFollowBaseSpeed * times;
        weenie._threatFollowDistantSpeed = normal._threatFollowDistantSpeed * times;
        weenie._threatEvasionSpeed = normal._threatEvasionSpeed * times;
    }

    // --- events ------------------------------------------------------------------------------------

    static readonly object adding = new();
    static volatile Action<Weenie>[] appears = [];
    static volatile Action<Weenie>[] dies = [];
    static bool watching, complained;

    // The game has no event for a weenie's end, so we look at each one every frame. The handle keeps its memory readable
    // after Unity has cleared the object away.
    sealed class Met(Weenie weenie)
    {
        public readonly Weenie Weenie = weenie;
        public readonly GcHandle Handle = new(weenie);
        public readonly HashSet<Action<Weenie>> Told = new();
        public Action<Weenie>[]? All;   // the functions there were when we last told them
    }

    static readonly List<Met> known = new();

    // For each new one, once it has started: spawned or placed by a level. Also for those that are there already.
    public static GameListener WhenAppears(Action<Weenie> action)
    {
        lock (adding) appears = [.. appears, action];
        Watch();
        return new GameListener { Undo = () => { lock (adding) appears = GameLoop.Without(appears, action); } };
    }

    // For each one that is destroyed, at most a frame later. Not for those that go because the scene does. It can be gone
    // from the scene by then: read its fields, but ask IsAlive() before you use its place or its parts.
    public static GameListener WhenDies(Action<Weenie> action)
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
        Hook.After(Weenie.Methods.Start, (Weenie weenie) => Meet(weenie));
        GameLoop.Run(() => { foreach (Weenie weenie in All) Meet(weenie); });
        GameLoop.EveryFrame(() =>
        {
            try
            {
                Look();
            }
            catch (Exception e)
            {
                // The game can be between two scenes; the next frame may be fine.
                if (!complained) Log.Error("looking for weenies", e);
                complained = true;
            }
        });
    }

    static void Meet(Weenie weenie)
    {
        if (known.All(k => k.Weenie.Ptr != weenie.Ptr)) known.Add(new Met(weenie));
    }

    static void Look()
    {
        if (known.Count == 0) return;
        Action<Weenie>[] all = appears;
        foreach (Met met in known.ToArray())
        {
            if (met.All != all)
            {
                met.All = all;
                foreach (Action<Weenie> action in all)
                    if (met.Told.Add(action)) Tell(action, met.Weenie, "when a weenie appeared");
            }
            bool destroyed = met.Weenie._isDestroyed;
            if (!destroyed && met.Weenie.IsAlive()) continue;
            known.Remove(met);
            if (destroyed)
                foreach (Action<Weenie> action in dies) Tell(action, met.Weenie, "when a weenie died");
            met.Handle.Dispose();
        }
    }

    static void Tell(Action<Weenie> action, Weenie weenie, string where)
    {
        try
        {
            action(weenie);
        }
        catch (Exception e)
        {
            Log.Error(where, e);
        }
    }
}
