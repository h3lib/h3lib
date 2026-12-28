using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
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

    // Hub Board, in the shared H3Lib: turns through all pages with a hand on ">", with a picture of each. "boards=on".
    static int asked;
    static ModPage? gone;
    static bool pull;
    static Vector3? aim;   // where the right hand points

    static TMP_Text? Find(Func<string, bool> right) => GameObjects.All<TMP_Text>().FirstOrDefault(t => t.text is { } s && right(s) && PathOf(t.transform).StartsWith("Hub Board"));
    static string Count => Find(s => s.Contains(" / "))?.text ?? "none";
    static string Title => Find(s => s.StartsWith("<b>") && s.EndsWith("</b>") && !s.Contains('\n'))?.text?[3..^4] ?? "";
    static TMP_Text? Body => GameObjects.All<TMP_Text>().FirstOrDefault(t => t.enableAutoSizing && PathOf(t.transform).StartsWith("Hub Board/Page/"));

    public static void AddPages()
    {
        ModPages.Add("Test page", "From <b>apptest</b>.");
        ModPages.Add("Live page", () => $"asked {++asked} times");
        ModPages.Add("Broken page", () => throw new InvalidOperationException("on purpose, for a page"));
        ModPages.Add("Long page", string.Join("\n", Enumerable.Range(1, 60).Select(i => $"Line {i} of a page that has far too much text on it")));
        gone = ModPages.Add("Going", "This page goes away.");
        ModPages.Add("Never there", "").Remove();
        Hook.After(Input.Methods.Update, (Input input) => { if (pull) input.rightTrigger = 1; });
        GameLoop.EveryFrame(() => { if (aim is { } at && GamePlayer.Hand(ControllerHand.Right) is { } hand) hand.LookAt(at); });
    }

    static void ToHand(Vector3 place, Vector3 off) => GamePlayer.Teleport(GamePlayer.Position + place - off - GamePlayer.Hand(ControllerHand.Right)!.position);

    static async GameTask Turn()
    {
        // In front of it, then a hand on the button.
        GamePlayer.Teleport(new Vector3(2, 0, 5.6f), new Vector3(0, 0, 1));
        await GameTask.Seconds(0.7f);
        ToHand(Find(s => s == ">")!.transform!.position, default);
        await GameTask.Seconds(0.3f);
        GamePlayer.Teleport(new Vector3(2, 0, 5.6f), new Vector3(0, 0, 1));
        await GameTask.Seconds(0.7f);
    }

    public static void Pictures(Action<string, bool> check, Action<string> photo, Action then) => GameTask.Run(async () =>
    {
        try
        {
            await Pages(check, photo);
        }
        catch (Exception e)
        {
            Log.Error("the board", e);
            check("the board's test ran to its end", false);
        }
        then();
    });

    static async GameTask Pages(Action<string, bool> check, Action<string> photo)
    {
        GamePlayer.Invincible = true;
        await GameTask.Seconds(12);   // the auto hub mod moves the player for a while
        check("the board has its buttons", Find(s => s == ">") != null);
        GamePlayer.Teleport(new Vector3(2, 0, -6), new Vector3(0, 0, 1));
        await GameTask.Seconds(1.5f);
        int was = asked;
        await GameTask.Seconds(2);
        check($"nobody near: the live page was asked {asked - was} times", asked == was);

        List<string> titles = [];
        int all = int.Parse(Count.Split(" / ")[1]);
        int first = File.Exists(ModData.Combine("board.txt")) && File.ReadAllText(ModData.Combine("board.txt")).StartsWith("start: 2") ? 2 : 1;
        check($"it starts at page {first}: {Count}", Count == $"{first} / {all}");
        for (int i = first + 1; i <= all; i++)
        {
            await Turn();
            string title = Title;
            titles.Add(title);
            string text = Body?.text ?? "";
            check($"touching > turns to page {i}: {Count}, {title}", Count == $"{i} / {all}");
            photo($"board{i}");
            await GameTask.Seconds(0.3f);
            if (title == "Mods")
            {
                Log.Info($"mods: {text.Replace("\n", " | ")}");
                check("the mods are on it, this one and H3Lib", text.Contains("Test: vendo apps") && text.Contains("<b>H3Lib</b>"));
            }
            if (title == "Live page")
            {
                int before = asked;
                await GameTask.Seconds(2);
                check($"the live page is asked again: {asked - before} times in 2 s, and shows it: {Body?.text}", asked - before is >= 3 and <= 5 && Body?.text == $"asked {asked} times");
            }
            if (title == "Broken page") check($"a page that fails says so: {text}", text.Contains("has an error"));
            if (title == "Long page") check($"long text is made smaller: {Body!.fontSize:0.000}, at most {Body.fontSizeMax:0.000}", Body.fontSize < Body.fontSizeMax);
            if (title == "Going")
            {
                gone!.Text = "Changed.";
                await GameTask.Seconds(0.8f);
                check($"changed text shows: {Body?.text}", Body?.text == "Changed.");
            }
        }
        check($"pages: {string.Join(", ", titles)}", new[] { "Mods", "Test page", "Live page", "Broken page", "Long page", "Going" }.All(titles.Contains) && !titles.Contains("Never there"));
        check("H3Lib made its settings file, or it was there", File.Exists(ModData.Combine("h3lib.cfg")));
        bool debug = Config.Load(ModData.Combine("h3lib.cfg")).GetBool("hub_board_debug", false);
        check($"numbers and errors only with hub_board_debug, now {debug}", titles.Contains("Numbers") == debug && titles.Contains("Errors") == debug);

        for (int i = 0; i < all && Title != "Going"; i++) await Turn();
        gone!.Remove();
        await GameTask.Seconds(0.8f);
        check($"a page that goes away: {Count}", Count == $"1 / {all - 1}");

        // Pointing from 1.5 m: beside the button first, then at it.
        GamePlayer.Teleport(new Vector3(2, 0, 6.2f), new Vector3(0, 0, 1));
        await GameTask.Seconds(1);
        Vector3 next = Find(s => s == ">")!.transform!.position;
        string last = Count;
        await PullAt(next + new Vector3(0, 0.3f, 0));
        check($"pointing 0.3 m above > does nothing: {last} -> {Count}", Count == last);
        await PullAt(next);
        check($"pointing at > with the trigger: {last} -> {Count}", Count == $"2 / {all - 1}");
        await PullAt(Find(s => s == "<")!.transform!.position);
        check($"and at <: {Count}", Count == last);
    }

    static async GameTask PullAt(Vector3 place)
    {
        aim = place;
        await GameTask.Seconds(0.2f);
        pull = true;
        await GameTask.Seconds(0.3f);
        (pull, aim) = (false, null);
        await GameTask.Seconds(0.3f);
    }
}
