using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using Footlong = H3Game.Footlong;
using DamageSummary = H3Game.Footlong.Damage.DamageSummary;
using Pose = H3Game.UnityEngine.Pose;
using Source = H3Game.Footlong.InteractionHand_InteractSource;
using UnityEngine = H3Game.UnityEngine;
using VendOS = H3Game.Footlong.VendOS.VendOS;

namespace AppTest;

// Listening to the game's events, with every kind of argument. They are raised on blank objects that the
// game doesn't know, so only we hear them; the last one is raised by the game.
static unsafe class Events
{
    static nint Blank(Il2CppClass type) => GcHandle.KeepForever(type.New());

    // Raises an event as the game's own code would, through the delegate's Invoke.
    static void Raise(nint owner, Il2CppClass type, string name, params nint[] args)
    {
        nint raise = type.Field(name).GetObject(owner);
        Il2Cpp.ClassOf(raise).Methods().First(m => m.Name == "Invoke").Invoke(raise, args);
    }

    public static void Run(VendOS os, Action<string, bool> check)
    {
        nint anObject = os.gameObject!, another = os._appContainer!;
        var heard = new List<string>();

        var hand = new Footlong.InteractionHand(Blank(Footlong.InteractionHand.GameClass));
        GameListener first = hand.ListenOnGrabbed((h, thing, source) => heard.Add($"1 {h!.Ptr == anObject} {thing!.Ptr == another} {source}"));
        hand.ListenOnGrabbed((h, thing, source) => heard.Add($"2 {source}"));
        Source game = Source.Game;
        Raise(hand, Footlong.InteractionHand.GameClass, "OnGrabbed", anObject, another, Arg.Of(&game));
        check($"two objects and an enum, two listeners: {string.Join(", ", heard)}", heard.SequenceEqual(["1 True True Game", "2 Game"]));
        heard.Clear();
        first.Stop();
        Raise(hand, Footlong.InteractionHand.GameClass, "OnGrabbed", anObject, another, Arg.Of(&game));
        check($"one stopped: {string.Join(", ", heard)}", heard.SequenceEqual(["2 Game"]));

        var player = new Footlong.Player(Blank(Footlong.Player.GameClass));
        Pose from = default, to = default, heardFrom = default, heardTo = default;
        from.position = new Vector3(1, 2, 3);
        to.position = new Vector3(4, 5, 6);
        to.rotation = new Quaternion(7, 8, 9, 10);
        player.ListenOnTeleport((a, b) => (heardFrom, heardTo) = (a, b));
        Raise(player, Footlong.Player.GameClass, "OnTeleport", Arg.Of(&from), Arg.Of(&to));
        check("two poses", heardFrom.position.z == 3 && heardTo.position.x == 4 && heardTo.rotation.w == 10);

        DamageSummary damage = default;
        for (int i = 0; i < sizeof(DamageSummary); i++) ((byte*)&damage)[i] = (byte)i;
        bool same = false;
        player.ListenOnTakeDamage(d =>
        {
            same = true;
            for (int i = 0; i < sizeof(DamageSummary); i++) same &= ((byte*)&d)[i] == (byte)i;
        });
        // Our numbers aren't real objects, so the garbage collector must not run into them: it doesn't, on the stack.
        Raise(player, Footlong.Player.GameClass, "OnTakeDamage", Arg.Of(&damage));
        check($"a big struct ({sizeof(DamageSummary)} bytes)", same);

        var target = new Footlong.ComplexTarget(Blank(Footlong.ComplexTarget.GameClass));
        float points = 0.5f, heardPoints = 0;
        Vector3 at = new(1, -2, 3), heardAt = default;
        target.ListenOnHitAction((p, a) => (heardPoints, heardAt) = (p, a));
        Raise(target, Footlong.ComplexTarget.GameClass, "OnHitAction", Arg.Of(&points), Arg.Of(&at));
        check("a float and a vector", heardPoints == 0.5f && heardAt.x == 1 && heardAt.y == -2 && heardAt.z == 3);

        var page = new Footlong.WristMenuPage(Blank(Footlong.WristMenuPage.GameClass));
        bool on = true, heardOn = false;
        page.ListenOnToggle(value => heardOn = value);
        Raise(page, Footlong.WristMenuPage.GameClass, "OnToggle", Arg.Of(&on));
        var knob = new Footlong.RotaryKnobAphysical(Blank(Footlong.RotaryKnobAphysical.GameClass));
        int index = -5, heardIndex = 0;
        knob.ListenOnIndexChanged(i => heardIndex = i);
        Raise(knob, Footlong.RotaryKnobAphysical.GameClass, "OnIndexChanged", Arg.Of(&index));
        var keypad = new Footlong.VirtualKeypad(Blank(Footlong.VirtualKeypad.GameClass));
        string? heardText = null;
        keypad.ListenOnValueChanged(text => heardText = text);
        Raise(keypad, Footlong.VirtualKeypad.GameClass, "OnValueChanged", Il2Cpp.String("1234"));
        check($"a bool, a number and text: {heardOn} {heardIndex} {heardText}", heardOn && heardIndex == -5 && heardText == "1234");

        bool after = false;
        knob.ListenOnIncrement(() => throw new InvalidOperationException("on purpose, in an event"));
        knob.ListenOnIncrement(() => after = true);
        Raise(knob, Footlong.RotaryKnobAphysical.GameClass, "OnIncrement");
        check("a failing listener doesn't stop the next", after);

        // The delegates and their targets are only held by the game now.
        Il2Cpp.Api.gc_collect(2);
        for (int i = 0; i < 2000; i++) Il2Cpp.String("filling the memory " + i);
        index = 9;
        Raise(knob, Footlong.RotaryKnobAphysical.GameClass, "OnIndexChanged", Arg.Of(&index));
        check("still heard after a garbage collection", heardIndex == 9);

        bool paused = false;
        GameListener pause = Footlong.Pause.ListenGamePaused(() => paused = true);
        pause.Stop();
        check("static event: listening and stopping", !paused);

        // Values a listener may change, asked for by the game's own code.
        var gravity = new Footlong.Gravity(UnityEngine.Object.FindObjectsOfType(Footlong.Gravity.GameClass.TypeObject, true)![0]!);
        Vector3 normal = gravity.GetPlayerGravity();
        GameListener half = gravity.ListenModifyPlayerGravity(g => g.Value *= 0.5f);
        Vector3 halved = gravity.GetPlayerGravity();
        half.Stop();
        Vector3 back = gravity.GetPlayerGravity();
        check($"player gravity {normal.y}, halved {halved.y}, back {back.y}", normal.y < -1 && MathF.Abs(halved.y - normal.y / 2) < 0.01f && back.y == normal.y);

        var sosig = new Footlong.Sosig(Blank(Footlong.Sosig.GameClass));
        sosig.ListenModifySpeed(s => s.Value *= 2);
        GameListener everyone = Footlong.Sosig.ListenModifySpeedGlobal(s => s.Value += 1);
        float speed = 3;
        sosig.ApplySpeedModifiers(ref speed);
        everyone.Stop();
        check($"Sosig speed 3, doubled and one more: {speed}", speed is 7 or 8);

        int navigated = 0;
        GameListener listener = os.ListenNavigated((_, to) => navigated++);
        os.NavigateAppState(new H3Game.Footlong.VendOS.App(os._appContainer!.GetComponentInChildren(H3Game.Footlong.VendOS.FivR.FivR.GameClass.TypeObject, true)!), 0);
        os.NavigateHome();
        listener.Stop();
        check($"raised by the game: {navigated} times", navigated == 2);
    }
}
