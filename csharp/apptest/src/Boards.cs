using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.TMPro;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// The two boards beside the hub's stairs ("Retrieval Roadmap", "Most Recent Retrieval"): are they text or a picture?
static class Boards
{
    static string PathOf(UnityEngine.Transform? t)
    {
        List<string> names = [];
        for (; t != null; t = t.parent) names.Insert(0, t.name!);
        return string.Join("/", names);
    }

    public static void Look(Action<string, bool> check)
    {
        string[] words = ["Retriev", "Roadmap", "Meatmas", "Industrial", "Core Updates", "Welcome, Handy"];
        TMP_Text[] texts = GameObjects.All<TMP_Text>().Where(t => t.text is { } s && words.Any(w => s.Contains(w, StringComparison.OrdinalIgnoreCase))).ToArray();
        foreach (TMP_Text t in texts)
            Log.Info($"board text '{t.text!.Replace("\n", " / ")}' at {t.transform!.position}, facing {t.transform.forward}, on {t.isActiveAndEnabled}: {PathOf(t.transform)}; {t.fontSize} high, box {new UnityEngine.RectTransform(t.transform).rect}, font {t.font?.name}, colour {t.color}");
        foreach (UnityEngine.Renderer r in GameObjects.All<UnityEngine.Renderer>())
        {
            string path = PathOf(r.transform), picture = r.sharedMaterial?.mainTexture?.name ?? "";
            if (new[] { "roadmap", "retrieval", "board", "sign", "banner" }.Any(w => (path + picture + r.sharedMaterial?.name).Contains(w, StringComparison.OrdinalIgnoreCase)))
                Log.Info($"board picture? {path} at {r.transform!.position}, material {r.sharedMaterial?.name}, texture {picture}");
        }
        Log.Info($"{texts.Length} board texts");
        if (texts.FirstOrDefault(t => t.text!.Contains("Meatmas")) is not { } one) return;
        string was = one.text!;
        one.text = was.Replace("Meatmas", "Changed by a mod");
        GameLoop.After(1.5f, () =>
        {
            check($"a board's text stays changed: {one.text!.Replace("\n", " / ")}", one.text.Contains("Changed by a mod"));
            one.text = was;
        });
    }

    // With the hubboard mod: each page from in front, then a hand on its ">" button.
    public static void Pictures(Action<string, bool> check, Action<string> photo, Action then)
    {
        static TMP_Text? Find(Func<string, bool> right) => GameObjects.All<TMP_Text>().FirstOrDefault(t => t.text is { } s && right(s) && PathOf(t.transform).StartsWith("Hub Board"));
        GamePlayer.Teleport(new Vector3(2, 0, 6.1f));
        GamePlayer.Invincible = true;
        for (int i = 0; i < 6; i++)
        {
            int n = i;
            GameLoop.After(12 + i * 2, () =>   // the auto hub mod moves the player for a while
            {
                if (n == 0) check("the board has its buttons", Find(s => s == ">") != null);
                GamePlayer.Teleport(new Vector3(2, 0, 5.6f), new Vector3(0, 0, 1));
                GameLoop.After(0.5f, () => photo($"board{n}"));
                GameLoop.After(1.2f, () =>
                {
                    string before = Find(s => s.Contains(" / "))?.text ?? "";
                    Vector3 off = Find(s => s == ">")!.transform!.position - GamePlayer.Hand(ControllerHand.Right)!.position;
                    GamePlayer.Teleport(GamePlayer.Position + off);
                    GameLoop.After(0.3f, () => check($"touching > turns the page: {before} -> {Find(s => s.Contains(" / "))?.text}", Find(s => s.Contains(" / "))?.text != before));
                });
            });
        }
        // Along the wall, to see how far everything stands out from it.
        GameLoop.After(25, () => GamePlayer.Teleport(new Vector3(0.2f, 0, 7.4f), new Vector3(1, 0, 0.25f)));
        GameLoop.After(25.6f, () => photo("side"));
        GameLoop.After(27, then);
    }
}
