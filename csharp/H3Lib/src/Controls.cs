using System;
using System.Collections.Generic;
using H3Game.Footlong;
using H3Lib.Unity;

namespace H3Lib;

public enum ControllerHand { Left, Right }

// Primary is A or X, Secondary is B or Y. StickLeft and so on: the stick pushed that way.
public enum ControllerButton
{
    Primary, Secondary, StickClick = 3, Trigger, Grip, Menu, StickLeft, StickRight, StickUp, StickDown,
}

// The player's controllers, with the button changes made in the game's settings.
//
//   Controls.WhenPressed(ControllerHand.Left, ControllerButton.Primary, () => ...);   // from anywhere
//   Controls.IsHeld(...), Controls.Stick(hand), Controls.Trigger(hand), Controls.Buzz(hand, 0.5f, 0.1f)
//
// The game still does its own thing with the button. The others are for Unity's thread, as in
// GameLoop.EveryFrame, and give nothing while the game has no controllers.
public static class Controls
{
    sealed record Listener(ControllerHand Hand, ControllerButton Button, bool Release, Action Action);

    static readonly object adding = new();
    static volatile Listener[] listeners = [];

    public static GameListener WhenPressed(ControllerHand hand, ControllerButton button, Action action) => Add(new(hand, button, false, action));
    public static GameListener WhenReleased(ControllerHand hand, ControllerButton button, Action action) => Add(new(hand, button, true, action));

    public static bool IsHeld(ControllerHand hand, ControllerButton button) =>
        Input.I?.GetButton((Input_XRKeyCode)button, (Input_XRHand)hand) ?? false;

    // -1 to 1, right and up are positive.
    public static Vector2 Stick(ControllerHand hand) =>
        Input.I?.GetAxis2D(Input_XRKeyCode.Stick, (Input_XRHand)hand) ?? default;

    // How far it is pulled, 0 to 1.
    public static float Trigger(ControllerHand hand) => Input.I?.GetAxis1D(Input_XRKeyCode.Trigger, (Input_XRHand)hand) ?? 0;
    public static float Grip(ControllerHand hand) => Input.I?.GetAxis1D(Input_XRKeyCode.Grip, (Input_XRHand)hand) ?? 0;

    // Vibration: strength 0 to 1.
    public static void Buzz(ControllerHand hand, float strength, float seconds) =>
        Haptic.I?.PlayHaptic(strength, seconds, hand == ControllerHand.Left ? Player_Handedness.Left : Player_Handedness.Right);

    static GameListener Add(Listener listener)
    {
        bool first;
        lock (adding)
        {
            first = listeners.Length == 0;
            listeners = [.. listeners, listener];
        }
        if (first && !started)
        {
            started = true;
            GameLoop.EveryFrame(Check);
        }
        return new GameListener { Undo = () => { lock (adding) listeners = GameLoop.Without(listeners, listener); } };
    }

    static void Check()
    {
        if (listeners.Length == 0) return;
        try
        {
            if (Input.I is { } input) Check(input);
        }
        catch (Exception e)
        {
            // The game can be between two scenes; the next frame may be fine.
            if (!complained) Log.Error("reading the controllers", e);
            complained = true;
        }
    }

    static bool started, complained;

    static void Check(Input input)
    {
        foreach (Listener l in listeners)
        {
            var (key, hand) = ((Input_XRKeyCode)l.Button, (Input_XRHand)l.Hand);
            if (!(l.Release ? input.GetButtonUp(key, hand) : input.GetButtonDown(key, hand))) continue;
            try
            {
                l.Action();
            }
            catch (Exception e)
            {
                Log.Error($"when {l.Hand} {l.Button} was {(l.Release ? "released" : "pressed")}", e);
            }
        }
    }
}
