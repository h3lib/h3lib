using System;
using System.Collections.Generic;
using System.Linq;
using H3Game.Footlong;
using H3Game.UnityEngine;
using H3Lib.Unity;

namespace H3Lib;

// In the game a healer, shield, ammo or juicer weenie only helps Sosigs. This is the same for the player.
public static unsafe partial class GameWeenies
{
    const float HealPerSecond = 5, Resist = 0.5f, Faster = 0.3f, Step = 0.25f;

    sealed class Helper(Weenie weenie, float strength)
    {
        public readonly Weenie Weenie = weenie;
        public readonly GcHandle Handle = new(weenie);
        public readonly WeenieModuleBuffing? Module = weenie.GetComponentInChildren<WeenieModuleBuffing>(true);
        public readonly float Strength = strength;
        public readonly Weenie_WeenieBehavior Behavior = weenie._defaultBehavior;
        public readonly float Speed = weenie._defaultSpeed;
        public GameObject? Beam;
        public GcHandle? BeamHandle;
        public bool Helps;
        public float Nearest = float.MaxValue, Waited;
        public bool Gone => Weenie._isDestroyed || !Weenie.IsAlive();
        // The ammo one has no reach of its own in the game.
        public float Reach => Module is { BuffRange: > 0 } m ? m.BuffRange : 10;
    }

    static readonly List<Helper> helpers = [];
    static readonly List<(GcHandle Handle, FirearmBase Gun)> supplied = [];
    static readonly Dictionary<PlayerEffect, GcHandle> given = new();   // the effects that are ours
    static bool helping;

    // Makes a weenie the player's own: friendly, it stays near them, and jumps to them when it is stuck. While it is
    // within its reach (10 m) it helps them as its kind helps Sosigs. The healer heals 5 health a second, the shield halves damage, the ammo one keeps the guns in the
    // player's hands full, and the juicers make the player walk 30% faster and hold guns steadier. The other kinds
    // only come along, and go for enemies as they always do.
    // strength: 2 heals twice as fast, gives twice the speed and doubles the shield. Only 1 was tried in the game.
    // Stop() ends the help, and the weenie stays friendly. It ends by itself with the weenie.
    public static GameListener HelpPlayer(Weenie weenie, float strength = 1)
    {
        if (!float.IsFinite(strength) || strength <= 0) throw new ArgumentOutOfRangeException(nameof(strength), "the strength must be more than 0");
        if (weenie.team != AIManager_Team.Friendly) SetTeam(weenie, AIManager_Team.Friendly);
        if (helpers.Find(h => h.Weenie.Ptr == weenie.Ptr) is { } before) End(before);
        Helper helper = new(weenie, strength);
        helpers.Add(helper);
        weenie._defaultBehavior = Weenie_WeenieBehavior.GuardPoint;
        if (!helping)
        {
            helping = true;
            GameLoop.Every(Step, Help);
            GameLoop.EveryFrame(() => { foreach (Helper h in helpers) Aim(h); });
        }
        return new GameListener { Undo = () => { if (helpers.Contains(helper)) End(helper); } };
    }

    static void End(Helper helper)
    {
        helpers.Remove(helper);
        if (!helper.Gone)
        {
            helper.Weenie._defaultBehavior = helper.Behavior;
            helper.Weenie._defaultSpeed = helper.Speed;
        }
        HideBeam(helper);
        helper.Handle.Dispose();
    }

    static void Help()
    {
        foreach (Helper gone in helpers.Where(h => h.Gone).ToArray()) End(gone);
        float heal = 0, speed = 0, resist = 0;
        bool ammo = false, steady = false;
        bool there = GamePlayer.IsAlive && GamePlayer.Head != null;
        for (int i = 0; i < helpers.Count; i++)
        {
            Helper h = helpers[i];
            h.Helps = false;
            if (!there) continue;
            Vector3 head = GamePlayer.Head!.position, ahead = GamePlayer.Facing;
            // Beside the head, where it can be seen: one on the right, the next on the left.
            float side = (i % 2 == 0 ? 1 : -1) * (0.7f + i / 2 * 0.4f);
            Vector3 spot = ahead * 0.8f + new Vector3(ahead.z, 0, -ahead.x) * side + new Vector3(0, 0.2f, 0);
            RaycastHit wall = default;
            if (Physics.Raycast(head, spot, ref wall, spot.magnitude + 0.3f, h.Weenie.LM_Env.value)) spot = spot * (MathF.Max(0, wall.distance - 0.3f) / spot.magnitude);
            h.Weenie.SetGuardPoint(head + spot);
            float far = (h.Weenie.transform!.position - head).magnitude;
            // It doesn't find its way around things, and the player can teleport.
            if (far < h.Nearest - 0.3f || far < 3) (h.Nearest, h.Waited) = (far, 0);
            else if ((h.Waited += Step) >= 2 || far > 20)
            {
                h.Weenie.transform.position = head + spot;
                (h.Nearest, h.Waited, far) = (float.MaxValue, 0, spot.magnitude);
            }
            h.Weenie._defaultSpeed = far > 3 ? MathF.Max(h.Speed, h.Weenie._sosigProtectionDistantSpeed) : h.Speed;
            if (h.Module == null || far > h.Reach || h.Weenie._isDisrupted) continue;
            h.Helps = true;
            switch (h.Module.Buff)
            {
                case WeenieModuleBuffing_BuffType.Healing: heal += HealPerSecond * Step * h.Strength; break;
                case WeenieModuleBuffing_BuffType.DamageResist: resist = MathF.Max(resist, MathF.Min(1, Resist * h.Strength)); break;
                case WeenieModuleBuffing_BuffType.Reloading: ammo = true; break;
                case WeenieModuleBuffing_BuffType.StatJuiceOffense: steady = true; break;
                case WeenieModuleBuffing_BuffType.StatJuiceSpeed: speed = MathF.Max(speed, Faster * h.Strength); break;
                case WeenieModuleBuffing_BuffType.StatJuiceAll: (steady, speed) = (true, MathF.Max(speed, Faster * h.Strength)); break;
            }
        }
        GamePlayer.SpeedBoost = 1 + speed;
        Supply(ammo);
        if (!there) return;
        Give(PlayerEffect.DamageResist, resist);
        Give(PlayerEffect.MuscleMeat, steady ? 1 : 0);
        if (heal > 0 && GamePlayer.Health < GamePlayer.MaxHealth) GamePlayer.Heal(heal);
    }

    // On or off, and leaves one alone that the player has from somewhere else.
    static void Give(PlayerEffect effect, float strength)
    {
        if (strength > 0)
        {
            if (GamePlayer.HasEffect(effect)) return;
            Forget(effect);
            GamePlayer.AddEffect(effect, 60, strength);
            StatusEffect? made = Player.I!._statusEffectCollection!._statusEffects?.LastOrDefault(e => e?.Def?.name == effect.ToString());
            if (made != null) given[effect] = GcHandle.Weak(made);
        }
        else if (given.TryGetValue(effect, out GcHandle? ours))
        {
            StatusEffectCollection all = Player.I!._statusEffectCollection!;
            if (all._statusEffects?.FirstOrDefault(e => e != null && e.Ptr == ours.Target) is { } still) all.RemoveEffect(still);
            Forget(effect);
        }
    }

    static void Forget(PlayerEffect effect)
    {
        if (given.Remove(effect, out GcHandle? old)) old.Dispose();
    }

    static void Supply(bool on)
    {
        FirearmBase[] held = !on ? [] : new[] { ControllerHand.Left, ControllerHand.Right }.Select(GameGuns.Held).Where(g => g != null).Select(g => g!).ToArray();
        foreach ((GcHandle handle, FirearmBase gun) in supplied.ToArray())
        {
            if (handle.Target != 0 && held.Any(g => g.Ptr == gun.Ptr)) continue;
            if (handle.Target != 0) GameGuns.SetInfiniteAmmo(gun, false);
            supplied.RemoveAll(s => s.Handle == handle);
            handle.Dispose();
        }
        foreach (FirearmBase gun in held)
        {
            if (GameGuns.HasInfiniteAmmo(gun)) continue;   // ours already, or a mod's
            GameGuns.SetInfiniteAmmo(gun, true);
            supplied.Add((GcHandle.Weak(gun), gun));
        }
    }

    // --- the beam ----------------------------------------------------------------------------------

    static void Aim(Helper h)
    {
        if (!h.Helps || h.Gone || GamePlayer.Head is not { } head)
        {
            HideBeam(h);
            return;
        }
        if (h.Beam == null || !h.Beam.IsAlive())
        {
            HideBeam(h);
            if (h.Module?.BeamPrefab is not { } prefab) return;
            h.Beam = GameObject.From(H3Game.UnityEngine.Object.Instantiate(prefab)?.Ptr ?? 0);
            if (h.Beam == null) return;
            h.BeamHandle = new GcHandle(h.Beam);
            h.Beam.SetActive(true);
        }
        Vector3 from = h.Weenie.transform!.position, way = head.position + new Vector3(0, -0.35f, 0) - from;
        Transform beam = h.Beam.transform!;
        beam.position = from;
        beam.forward = way;
        beam.localScale = new Vector3(h.Module!.BeamThickness, h.Module.BeamThickness, way.magnitude);
    }

    static void HideBeam(Helper h)
    {
        if (h.Beam != null && h.Beam.IsAlive()) H3Game.UnityEngine.Object.Destroy(h.Beam);
        h.Beam = null;
        h.BeamHandle?.Dispose();
        h.BeamHandle = null;
    }
}
