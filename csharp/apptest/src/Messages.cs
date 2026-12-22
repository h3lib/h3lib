using System;
using System.Linq;
using H3Lib;
using H3Game;
using H3Lib.Unity;
using SavedActivity = H3Game.Footlong.SavedActivity;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// GameMessage: the pop-up shows our text and nothing goes into the saved activities.
static class Messages
{
    static int before = -1;   // activities when Show was called; -1: another mod's message is expected

    static ActivityTracker Tracker => new(UnityEngine.Object.FindObjectsOfType(ActivityTracker.GameClass.TypeObject, false)![0]!);

    // IReadOnlyList in the game's code, a List<SavedActivity> really.
    static int Saved()
    {
        nint list = Tracker.Activities;
        Log.Info($"activities are a {Il2Cpp.ClassOf(list).Name}");
        return GameList<SavedActivity?>.From(list, GameItem.Object(SavedActivity.From))!.Count + (Tracker.TemporaryActivities?.Count ?? 0);
    }

    public static void Show(Action<string, bool> check)
    {
        before = Saved();
        // From another thread, as a mod might.
        System.Threading.Tasks.Task.Run(() =>
        {
            GameMessage.Show("Hello from a mod", "This is <b>H3Lib</b> speaking. The vendo is behind you.");
            GameMessage.Show("The second one", "waits for the first");
        });
    }

    public static void Look(UnityEngine.Transform camera, Action<string, bool> check)
    {
        Toast toast = Tracker.toast!;
        check($"message: '{toast.titleText!.text}', '{toast.descriptionText!.text}'", before < 0 || toast.titleText.text == "Hello from a mod");
        check($"it is on show, {toast.canvasGroup!.alpha:0.00}", toast.canvasGroup.alpha > 0.5f && toast.gameObject!.activeInHierarchy);
        if (before >= 0) check($"nothing saved, {before} activities", Saved() == before);
        UnityEngine.Transform t = toast.transform!;
        Log.Info($"pop-up at {t.position}, scale {t.lossyScale.x}, under {t.parent?.name}");
        UnityEngine.Transform eyes = UnityEngine.Camera.main!.transform!;
        camera.position = eyes.position;
        camera.LookAt(t);
    }
}
