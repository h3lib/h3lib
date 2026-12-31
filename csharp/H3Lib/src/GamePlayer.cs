using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using H3Game.UnityEngine;
using H3Lib.Unity;
using DamageSummary = H3Game.Footlong.Damage.DamageSummary;

namespace H3Lib;

// The player: health, place, walking speed, money.
//
//   GamePlayer.WhenHurt(damage => Log.Info($"ouch, {damage.amount}"));   // these four from anywhere,
//   GamePlayer.WhenDies(_ => ...);                                       // OnLoad included
//   GamePlayer.Invincible = true;
//   GamePlayer.SpeedScale = 2;
//
//   GamePlayer.Heal();
//   GamePlayer.Teleport(GamePlayer.Position + GamePlayer.Facing * 3);
//
// The rest is for Unity's thread only. While there is no player, numbers are 0 and actions do nothing.
// For anything else there is the game's own Player.I.
public static unsafe class GamePlayer
{
    // --- health ------------------------------------------------------------------------------------

    // Setting it makes no sound and doesn't count as being hurt or healed.
    public static float Health
    {
        get => Player.I?.CurrentHealth ?? 0;
        set => Player.I?.SetHealth(value);
    }

    public static float MaxHealth => Player.I?.MaxHealth ?? 0;
    public static bool IsAlive => Player.I?.IsAlive ?? false;

    // All the way, or by an amount, which the game counts as healing.
    public static void Heal() => Health = MaxHealth;
    public static void Heal(float amount) => Player.I?.Heal(amount);

    // As if something hit the player, with the game's sound and red flash. Armour and difficulty don't change
    // the amount. It can kill, and the game adds it to the saved "damage taken" number.
    public static void Hurt(float amount)
    {
        if (Player.I is not { } player) return;
        DamageSummary damage = default;
        damage.amount = amount;
        damage.position = player.Torso?.position ?? default;
        damage.normal = Facing;
        damage.direction = -Facing;
        player.Damage(damage, true, true, false, false);
    }

    static volatile bool invincible, keepingInvincible;

    // Stays on in the next scenes, until you turn it off. It takes effect in the next frame.
    public static bool Invincible
    {
        get => invincible;
        set
        {
            if (invincible == value) return;
            invincible = value;
            if (!value)
            {
                GameLoop.Run(() => { if (!invincible && Player.I is { } p) p.invincible = false; });
                return;
            }
            lock (adding)
            {
                if (keepingInvincible) return;
                keepingInvincible = true;
            }
            GameLoop.EveryFrame(() => { if (invincible && Player.I is { invincible: false } p) p.invincible = true; });
        }
    }

    // --- events ------------------------------------------------------------------------------------

    static readonly object adding = new();
    static volatile Action<DamageSummary>[] hurt = [], dies = [];
    static bool watching;
    static GameListener? hurtListener, diesListener;

    public static void WhenHurt(Action<DamageSummary> action)
    {
        lock (adding) hurt = [.. hurt, action];
        Watch();
    }

    // With what did it.
    public static void WhenDies(Action<DamageSummary> action)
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
        GameLoop.WhenPlayerAppears(player =>
        {
            // The last scene's player is gone.
            hurtListener?.Stop();
            diesListener?.Stop();
            hurtListener = player.ListenOnTakeDamage(d => Tell(hurt, d, "when the player was hurt"));
            diesListener = player.ListenOnDie(d => Tell(dies, d, "when the player died"));
        });
    }

    static void Tell(Action<DamageSummary>[] actions, DamageSummary damage, string where)
    {
        foreach (Action<DamageSummary> action in actions)
        {
            try
            {
                action(damage);
            }
            catch (Exception e)
            {
                Log.Error(where, e);
            }
        }
    }

    // --- clothes ------------------------------------------------------------------------------------

    // What the player wears, with the place it is worn. Gloves can be there twice, the left one first.
    public static List<(ItemWearableDef_Slot Place, ItemDef Item)> Worn
    {
        get
        {
            var worn = new List<(ItemWearableDef_Slot, ItemDef)>();
            if (Player.I?.wearableSlots is not { } on) return worn;
            foreach (WearableSlot? slot in (WearableSlot?[])[on.head, on.face, on.chest, on.belt, on.backpack, on.ears, on.outfit, on.gloveLeft, on.gloveRight])
                if (slot?.Worn is { } thing && GameItems.Of(thing.gameObject!) is { } item) worn.Add((slot.slot, item));
            return worn;
        }
    }

    // --- place -------------------------------------------------------------------------------------

    // Where the player stands: at their feet.
    public static Vector3 Position => Player.I?.CharacterController?.transform?.position ?? default;

    public static Transform? Head => Player.I?.Head;
    public static Transform? Hand(ControllerHand hand) => Player.I?.GetHandTransform((Input_XRHand)hand);

    // The way the player faces, level with the ground and 1 long.
    public static Vector3 Facing
    {
        get
        {
            Transform? head = Head;
            if (head == null) return Vector3.forward;
            Vector3 ahead = head.forward;
            // Looking straight up or down, the chin or the top of the head points there.
            if (ahead.x * ahead.x + ahead.z * ahead.z < 0.01f) ahead = ahead.y > 0 ? -head.up : head.up;
            float flat = MathF.Sqrt(ahead.x * ahead.x + ahead.z * ahead.z);
            return flat < 0.001f ? Vector3.forward : new Vector3(ahead.x / flat, 0, ahead.z / flat);
        }
    }

    // Puts the player's feet there at once, with their hands and what they hold. See GameWorld.StandingPlace
    // for a good spot.
    public static void Teleport(Vector3 position) => Teleport(position, Facing);
    public static void Teleport(Vector3 position, Vector3 facing) => Player.I?.Teleport(position, facing, false);

    // --- walking speed -----------------------------------------------------------------------------

    static volatile float speedScale = 1;
    static bool hooked;
    static delegate* unmanaged<nint, nint, void> origUpdate, origFixedUpdate;

    // Walking and running: 1 is the game's own, 2 twice as fast. Stays in the next scenes. Several mods can do
    // this at once: 2 and 3 give 6.
    public static float SpeedScale
    {
        get => speedScale;
        set
        {
            if (!float.IsFinite(value) || value < 0) throw new ArgumentOutOfRangeException(nameof(value), "the speed must be 0 or more");
            speedScale = value;
            if (value != 1) HookSpeed();
        }
    }

    // On top of SpeedScale, for the library itself: a mod that sets that one doesn't undo this.
    static volatile float boost = 1;

    internal static float SpeedBoost
    {
        set
        {
            boost = value;
            if (value != 1) HookSpeed();
        }
    }

    static void HookSpeed()
    {
        lock (adding)
        {
            if (hooked) return;
            hooked = true;
            if (MonoLayer.Active)
            {
                foreach (Il2CppMethod moves in new[] { LocomotionController.Methods.Update, LocomotionController.Methods.FixedUpdate })
                {
                    Speeds? before = null;
                    Hook.Before(moves, (LocomotionController controller) => before = speedScale * boost == 1 ? null : Faster(controller, speedScale * boost));
                    Hook.After(moves, (LocomotionController controller) => { if (before != null) PutBack(controller, before); });
                }
                return;
            }
            Hook.Install(LocomotionController.Methods.Update,
                (delegate* unmanaged<nint, nint, void>)&UpdateHook, o => origUpdate = (delegate* unmanaged<nint, nint, void>)o);
            Hook.Install(LocomotionController.Methods.FixedUpdate,
                (delegate* unmanaged<nint, nint, void>)&FixedUpdateHook, o => origFixedUpdate = (delegate* unmanaged<nint, nint, void>)o);
        }
    }

    [UnmanagedCallersOnly]
    static void UpdateHook(nint self, nint method) => Move(self, method, origUpdate);

    [UnmanagedCallersOnly]
    static void FixedUpdateHook(nint self, nint method) => Move(self, method, origFixedUpdate);

    // The game's numbers are only different while it works out the movement. So its settings, and other mods
    // that do the same, always find the real ones.
    static void Move(nint self, nint method, delegate* unmanaged<nint, nint, void> original)
    {
        float scale = speedScale * boost;
        if (scale == 1)
        {
            original(self, method);
            return;
        }
        var controller = new LocomotionController(self);
        Speeds? before = Faster(controller, scale);
        original(self, method);
        if (before != null) PutBack(controller, before);
    }

    sealed record Speeds(float Walk, float Sprint, float[] Swings);

    // Gives what they were.
    static Speeds? Faster(LocomotionController controller, float scale)
    {
        Speeds? before = null;
        try
        {
            (float walk, float sprint) = (controller.walkSpeed, controller.sprintSpeed);
            // For those who walk by swinging their arms.
            GameArray<float>? speeds = LocomotionController.ArmswingerBaseSpeedValues;
            float[] swings = speeds == null ? [] : [.. speeds];
            before = new Speeds(walk, sprint, swings);
            controller.walkSpeed = walk * scale;
            controller.sprintSpeed = sprint * scale;
            for (int i = 0; i < swings.Length; i++) speeds![i] = swings[i] * scale;
        }
        catch (Exception e)
        {
            speedScale = boost = 1;   // or it would fill the log
            Log.Error("GamePlayer.SpeedScale, now off", e);
        }
        return before;
    }

    static void PutBack(LocomotionController controller, Speeds before)
    {
        try
        {
            controller.walkSpeed = before.Walk;
            controller.sprintSpeed = before.Sprint;
            GameArray<float>? speeds = LocomotionController.ArmswingerBaseSpeedValues;
            for (int i = 0; i < before.Swings.Length; i++) speeds![i] = before.Swings[i];
        }
        catch (Exception e)
        {
            speedScale = boost = 1;
            Log.Error("GamePlayer.SpeedScale, now off", e);
        }
    }

    // --- money and experience ----------------------------------------------------------------------

    // These are the player's real ones: what you give or take is saved with their game.

    public static int Money => EconomyManager.I == null ? 0 : EconomyManager.CurrentMoney;

    public static void GiveMoney(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        if (EconomyManager.I != null) EconomyManager.AddCurrency(new Currencies { Money = amount });
    }

    // False, and nothing is taken, if they don't have that much.
    public static bool TakeMoney(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        if (EconomyManager.I == null || EconomyManager.CurrentMoney < amount) return false;
        EconomyManager.SubtractCurrency(new Currencies { Money = amount });
        return true;
    }

    public static int Experience => ExperienceManager.I == null ? 0 : ExperienceManager.CurrentExperience;
    public static int Level => ExperienceManager.I == null ? 0 : ExperienceManager.GetCurrentLevel();

    public static void GiveExperience(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        if (ExperienceManager.I != null) ExperienceManager.AwardExperience(amount);
    }

    // --- effects -------------------------------------------------------------------------------------

    // Gives the player a power-up's effect for some seconds, false if there is no player. strength is the game's
    // "magnitude": what it means differs per effect. For LowGravity it is how much of the gravity goes away.
    public static bool AddEffect(PlayerEffect effect, float seconds, float strength = 1)
    {
        if (Player.I?._statusEffectCollection is not { } effects) return false;
        Il2CppClass works = effect switch
        {
            PlayerEffect.Healing => HealingStatusEffect.GameClass,
            PlayerEffect.LowGravity => LowGravityStatusEffect.GameClass,
            _ => StatusEffect.GameClass,   // the rest of the game only asks whether it is there
        };
        effects.AddEffect(DefOf(effect), works.TypeObject, seconds, strength);
        return true;
    }

    public static bool HasEffect(PlayerEffect effect) => Player.I?._statusEffectCollection?.HasEffect(DefOf(effect)) == true;

    static StatusEffectDef DefOf(PlayerEffect effect) =>
        GameContent.All<StatusEffectDef>().FirstOrDefault(d => d.name == effect.ToString()) ?? throw new MissingMemberException($"the game has no effect {effect}");
}

// The effects of the game's power-ups. The one for slow motion doesn't slow anything by itself:
// GameWorld.SlowMotion does.
public enum PlayerEffect { DamageResist, Ghost, Healing, InfiniteAmmo, LowGravity, MuscleMeat, QuadDamage }
