using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using Interactable = H3Game.Footlong.Interactable;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// GamePlayer. Being hurt, healing and grabbing are counted in the player's saved game, so they are only tried
// with "damage=on" in apptest.cfg.
static class PlayerTests
{
    static readonly List<string> heard = [];

    public static bool Damage => Config.Load(ModData.Combine("apptest.cfg")).GetBool("damage", false);

    public static void Listen()
    {
        GamePlayer.WhenHurt(d => heard.Add($"hurt {d.amount:0.##}"));
        GamePlayer.WhenDies(_ => heard.Add("died"));
    }

    static float Apart(Vector3 a, Vector3 b) => (a - b).magnitude;

    public static void Run(Action<string, bool> check)
    {
        Player player = Player.I!;
        float health = GamePlayer.Health, max = GamePlayer.MaxHealth;
        check($"health {health} of {max}, alive {GamePlayer.IsAlive}", GamePlayer.IsAlive && health > 0 && health <= max && health == player.CurrentHealth);
        GamePlayer.Health = health * 0.9f;
        float less = GamePlayer.Health;
        GamePlayer.Heal();
        float full = GamePlayer.Health;
        GamePlayer.Health = health;
        check($"health set to {less}, healed to {full}, back to {GamePlayer.Health}; heard '{string.Join(", ", heard)}'",
            MathF.Abs(less - health * 0.9f) < 0.01f && full == max && GamePlayer.Health == health && heard.Count == 0);

        int money = GamePlayer.Money, experience = GamePlayer.Experience;
        check($"money {money}, experience {experience}, level {GamePlayer.Level}", money >= 0 && experience >= 0 && money == EconomyManager.CurrentMoney);

        Place(player, check);
        Teleport(player, check);
        Speed(player, check);

        bool before = player.invincible;
        GamePlayer.Invincible = true;
        GameLoop.After(0.5f, () =>
        {
            check($"invincible: {before}, then {player.invincible}", player.invincible && GamePlayer.Invincible);
            if (Damage) Hurt(player, check);
            GamePlayer.Invincible = false;
            GameLoop.After(0.2f, () =>
            {
                check($"no longer invincible: {player.invincible}", !player.invincible);
                if (!Damage) Log.Info("hurting the player not tried: it changes their saved statistics (apptest.cfg damage=on)");
                player.invincible = before;
            });
        });
        GameLoop.After(5, () => check($"money {GamePlayer.Money} and experience {GamePlayer.Experience} as before", GamePlayer.Money == money && GamePlayer.Experience == experience));
    }

    static void Place(Player player, Action<string, bool> check)
    {
        Vector3 at = GamePlayer.Position, head = GamePlayer.Head!.position, facing = GamePlayer.Facing;
        Vector3 left = GamePlayer.Hand(ControllerHand.Left)!.position, right = GamePlayer.Hand(ControllerHand.Right)!.position;
        Log.Info($"feet {at}, player object {player.transform!.position}, playspace {player.Playspace!.position}, head {head}, hands {left} {right}, facing {facing}");
        check($"the feet are {head.y - at.y:0.00} m below the head and {MathF.Sqrt((head.x - at.x) * (head.x - at.x) + (head.z - at.z) * (head.z - at.z)):0.00} m aside",
            head.y - at.y is > 0.3f and < 2.5f && MathF.Abs(head.x - at.x) < 0.5f && MathF.Abs(head.z - at.z) < 0.5f);
        check("facing is level and 1 long", facing.y == 0 && MathF.Abs(facing.magnitude - 1) < 0.001f);
    }

    // There and back before the next frame, so that nothing else notices.
    static void Teleport(Player player, Action<string, bool> check)
    {
        Vector3 at = GamePlayer.Position, facing = GamePlayer.Facing, head = GamePlayer.Head!.position, hand = GamePlayer.Hand(ControllerHand.Right)!.position;
        Vector3 to = at + new Vector3(0.5f, 0, 0.5f), handHeard = default;
        int teleports = 0;
        // Only with damage=on: grabbing can count for the player's work orders.
        UnityEngine.GameObject? gun = Damage ? GameItems.SpawnInFront(GameItems.Find("AK74")!) : null;
        InteractionHand holding = player.RightInteractionHand!;
        if (gun != null) holding.ForceGrab(gun.GetComponentInChildren<FirearmBase>()!.interactable, null, InteractionHand_GrabInput.Grip);
        Vector3 gunAt = gun?.transform!.position ?? default;

        GameListener listener = player.ListenOnTeleport((from, there) =>
        {
            teleports++;
            handHeard = there.position;
            Log.Info($"the game says teleported from {from.position} to {there.position}");
        });
        GamePlayer.Teleport(to);
        Vector3 there = GamePlayer.Position, headThere = GamePlayer.Head!.position, handThere = GamePlayer.Hand(ControllerHand.Right)!.position, facingThere = GamePlayer.Facing;
        Vector3 gunThere = gun?.transform!.position ?? default;
        GamePlayer.Teleport(at, facing);
        listener.Stop();
        Vector3 back = GamePlayer.Position, headBack = GamePlayer.Head!.position;

        check($"teleported from {at} to {there}, asked {to}", Apart(there, to) < 0.05f);
        check($"the head moved by {headThere - head}, the hand by {handThere - hand}", Apart(headThere - head, to - at) < 0.1f && Apart(handThere - hand, to - at) < 0.1f);
        check($"still facing {facingThere}, was {facing}", Apart(facingThere, facing) < 0.02f);
        check($"heard of {teleports} teleports", teleports == 2);
        check($"back at {back}, head {Apart(headBack, head):0.000} m off", Apart(back, at) < 0.02f && Apart(headBack, head) < 0.02f);
        if (gun != null)
        {
            // At once it is twice as far as the player: the game moves it with the hand and then again.
            Log.Info($"the gun in the hand moved by {gunThere - gunAt}");
            check($"still holding {GameItems.Held(ControllerHand.Right)?.name}", GameItems.Held(ControllerHand.Right) != null);
            holding.ForceDrop();
            UnityEngine.Object.Destroy(gun);
        }
        GameLoop.After(0.3f, () => Log.Info($"a little later the feet are at {GamePlayer.Position}, were {at} (the stick test also moves the player)"));
    }

    // How fast the stick moves the player now. It doesn't really move them.
    public static float Pace()
    {
        LocomotionController walking = Player.I!.LocomotionController!;
        RaycastCharacterController body = Player.I.CharacterController!;
        Input input = Input.I!;
        (Vector2 left, Vector2 right, Vector3 move) = (input.leftStick, input.rightStick, body.moveVector);
        try
        {
            if (walking.moveHand == Input_XRHand.Left) input.leftStick = new Vector2(0, 0.95f);
            else input.rightStick = new Vector2(0, 0.95f);
            body.moveVector = default;
            walking.Update();
            walking.FixedUpdate();
            return body.moveVector.magnitude;
        }
        finally
        {
            (input.leftStick, input.rightStick, body.moveVector) = (left, right, move);
        }
    }

    // Pushes the stick, has the game work out the movement at two speeds, and takes it all back before it moves.
    static void Speed(Player player, Action<string, bool> check)
    {
        LocomotionController walking = player.LocomotionController!;
        RaycastCharacterController body = player.CharacterController!;
        Input input = Input.I!;
        Log.Info($"walks {walking.walkSpeed}, sprints {walking.sprintSpeed}, smooth {walking.smoothMoveEnabled} {walking.smoothMoveMode}, stick {walking.moveHand}, "
            + $"arm swinging {string.Join(" ", LocomotionController.ArmswingerBaseSpeedValues ?? Enumerable.Empty<float>())}, time scale {TimeManager.LocomotionTimeScale}");
        (float walk, float sprint) = (walking.walkSpeed, walking.sprintSpeed);
        (Vector2 left, Vector2 right, Vector3 move) = (input.leftStick, input.rightStick, body.moveVector);

        Vector3 Moves(float scale)
        {
            GamePlayer.SpeedScale = scale;
            if (walking.moveHand == Input_XRHand.Left) input.leftStick = new Vector2(0, 0.95f);
            else input.rightStick = new Vector2(0, 0.95f);
            body.moveVector = default;
            walking.Update();
            Vector3 afterUpdate = body.moveVector;
            walking.FixedUpdate();
            Log.Info($"speed {scale}: move {afterUpdate} after Update, {body.moveVector} after FixedUpdate");
            return body.moveVector;
        }

        Vector3 once = default, thrice = default;
        try
        {
            once = Moves(1);
            thrice = Moves(3);
        }
        finally
        {
            GamePlayer.SpeedScale = 1;
            input.leftStick = left;
            input.rightStick = right;
            body.moveVector = move;
        }
        check("the game's own speeds are untouched", walking.walkSpeed == walk && walking.sprintSpeed == sprint);
        if (once.magnitude < 0.001f) Log.Warn("the stick doesn't move the player with these settings, so the speed isn't tested");
        else check($"three times the speed: {once.magnitude:0.00}, then {thrice.magnitude:0.00}", MathF.Abs(thrice.magnitude / once.magnitude - 3) < 0.05f);
    }

    // Called while invincible.
    static void Hurt(Player player, Action<string, bool> check)
    {
        float health = GamePlayer.Health, part = GamePlayer.MaxHealth * 0.02f;
        double? Taken() => PlayStatsManager.I?.Stats?.DamageTaken;
        double? taken = Taken();
        heard.Clear();
        GamePlayer.Hurt(part);
        check($"hurt while invincible: {health}, then {GamePlayer.Health}; heard '{string.Join(", ", heard)}'", GamePlayer.Health == health);
        player.invincible = false;
        heard.Clear();
        GamePlayer.Hurt(part);
        float hurt = GamePlayer.Health;
        check($"hurt by {part}: {health}, then {hurt}; heard '{string.Join(", ", heard)}'", MathF.Abs(health - hurt - part) < 0.01f && heard.Count == 1);
        GamePlayer.Heal(part / 2);
        check($"healed by {part / 2}: {GamePlayer.Health}", MathF.Abs(GamePlayer.Health - hurt - part / 2) < 0.01f);
        GamePlayer.Heal(GamePlayer.MaxHealth);
        check($"healed by too much: {GamePlayer.Health}", GamePlayer.Health == GamePlayer.MaxHealth);
        GamePlayer.Health = health;
        Log.Info($"the saved damage taken went from {taken} to {Taken()}");
    }
}
