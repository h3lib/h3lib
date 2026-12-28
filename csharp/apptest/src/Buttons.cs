using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// Controls and the managers' I. The buttons are pressed by writing into the game's Input after it has read
// the controllers.
static unsafe class Buttons
{
    static readonly List<string> heard = [];
    static delegate* unmanaged<nint, nint, void> origUpdate;
    static int frame = -1;   // since the test started

    public static void Listen()
    {
        Controls.WhenPressed(ControllerHand.Left, ControllerButton.Primary, () => throw new InvalidOperationException("on purpose, for a button"));
        foreach (ControllerHand hand in Enum.GetValues<ControllerHand>())
            foreach (ControllerButton button in Enum.GetValues<ControllerButton>())
            {
                Controls.WhenPressed(hand, button, () => heard.Add($"{hand} {button} down"));
                Controls.WhenReleased(hand, button, () => heard.Add($"{hand} {button} up"));
            }
    }

    [UnmanagedCallersOnly]
    static void Update(nint self, nint method)
    {
        origUpdate(self, method);
        Press(new Input(self));
    }

    static void Press(Input input)
    {
        if (frame < 0) return;
        frame++;
        input.leftPrimaryButton = frame is >= 5 and < 15;
        input.rightTrigger = frame is >= 20 and < 30 ? 1 : 0;
        input.leftStick = frame is >= 35 and < 45 ? new Vector2(0, 0.95f) : default;
    }

    public static void Run(Action<string, bool> check)
    {
        Managers(check);
        if (Pc.Is) Hook.After(Input.Methods.Update, (Input input) => Press(input));
        else Hook.Install(Input.Methods.Update, (delegate* unmanaged<nint, nint, void>)&Update, o => origUpdate = (delegate* unmanaged<nint, nint, void>)o);
        heard.Clear();
        frame = 0;
        bool held = false, other = false;
        float trigger = 0, stick = 0;
        GameLoop.EveryFrame(() =>
        {
            if (frame is > 6 and < 14)
            {
                held |= Controls.IsHeld(ControllerHand.Left, ControllerButton.Primary);
                other |= Controls.IsHeld(ControllerHand.Right, ControllerButton.Primary);
            }
            trigger = System.Math.Max(trigger, Controls.Trigger(ControllerHand.Right));
            stick = System.Math.Max(stick, Controls.Stick(ControllerHand.Left).y);
        });
        GameLoop.After(1.5f, () =>
        {
            frame = -1;
            check($"buttons heard: {string.Join(", ", heard)}", heard.SequenceEqual([
                "Left Primary down", "Left Primary up", "Right Trigger down", "Right Trigger up", "Left StickUp down", "Left StickUp up"]));
            check($"held {held}, the other hand {other}, trigger {trigger:0.00}, stick {stick:0.00}", held && !other && trigger == 1 && stick == 0.95f);
            Controls.Buzz(ControllerHand.Left, 0.5f, 0.1f);
            Log.Info($"buzzed; the game says vibration is {(Haptic.I!.supported ? "" : "not ")}supported here");
        });
    }

    static void Managers(Action<string, bool> check)
    {
        Same<Player>(Player.GameClass, Player.I);
        Same<Input>(Input.GameClass, Input.I);
        Same<Haptic>(Haptic.GameClass, Haptic.I);
        Same<Items>(Items.GameClass, Items.I);
        Same<Gravity>(Gravity.GameClass, Gravity.I);
        Same<InventoryManager>(InventoryManager.GameClass, InventoryManager.I);
        Same<H3Game.ActivityTracker>(H3Game.ActivityTracker.GameClass, H3Game.ActivityTracker.I);
        Same<DeathPlane>(DeathPlane.GameClass, DeathPlane.I);
        Same<FacilitySpawnRoom>(FacilitySpawnRoom.GameClass, FacilitySpawnRoom.I);

        void Same<T>(Il2CppClass c, Il2CppObject? i)
        {
            nint found = UnityEngine.Object.FindObjectsOfType(c.TypeObject, true)?.FirstOrDefault()?.Ptr ?? 0;
            check($"{c.Name}.I is {(i == null ? "none" : "the one in the scene")}", (i?.Ptr ?? 0) == found);
        }
    }
}
