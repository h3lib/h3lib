using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.SharedUI;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// WristMenu.Page: goes to the page and presses every kind of row.
static class WristPages
{
    static readonly List<string> heard = [];
    static WristPage? page;
    static WristSwitch? on;
    static WristNumber? pull;
    static WristChoice? speed;
    static WristText? live;
    static WristButton? press;
    static int asked;

    public static void Listen()
    {
        page = WristMenu.Page("Test page");
        page.Text("Every kind of row. This line is long on purpose, to see whether it wraps and what is below it moves down.");
        page.Heading("Gravity");
        on = page.Switch("Low gravity", "page_on", false, v => heard.Add($"on {v}"));
        pull = page.Number("Pull", 0, 2, "page_pull", 1, v => heard.Add(FormattableString.Invariant($"pull {v}")), step: 0.25f, format: v => $"{v * 100:0} %");
        pull.ShownWhen = () => on.Value;
        speed = page.Choice("Speed", ["Slow", "Normal", "Fast"], "page_speed", "Normal", i => heard.Add($"speed {i}"));
        live = page.Text(() => $"Asked {++asked} times.");
        press = page.Button("Press me", () => heard.Add("pressed"));
        page.Text(() => throw new InvalidOperationException("on purpose, in a page's text"));
        page.Button("Never", () => { }).ShownWhen = () => throw new InvalidOperationException("on purpose, in ShownWhen");
        for (int i = 1; i <= 4; i++) page.Button($"Further down {i}", () => { });
    }

    public static void Run(Action<string, bool> check, Action<string> photo)
    {
        GameTask.Run(async () =>
        {
            WristMenuManager menu = GameObjects.All<WristMenuManager>(true).First(m => m.wristMenuOpen != null);
            try
            {
                await Try(check, photo, menu);
            }
            catch (Exception e)
            {
                Log.Error("wrist page test", e);
                check("wrist page test ran to the end", false);
            }
            Wrist.Shown = null;
            WristMenu.Close();
        });
    }

    static async GameTask Try(Action<string, bool> check, Action<string> photo, WristMenuManager menu)
    {
        Config saved = Config.Shared(ModData.Combine("apptest.cfg"));
        Wrist.Open(menu, Player.I!.Head!);
        await GameTask.Seconds(1.5f);
        UnityEngine.GameObject open = menu.wristMenuOpen!;
        Wrist.Click(Wrist.Buttons(open).Single(b => b._wristMenuState == WristMenu.ModsState).GetComponent<ReactiveButton>()!);
        Wrist.Shown = open;
        await GameTask.Seconds(0.5f);
        photo("mods");
        await GameTask.Seconds(0.5f);
        check("the page's button is there, before the mods' own", page!.Opener.Component is { } b && b.transform!.parent!.parent!.GetSiblingIndex() == 0);
        check("its rows aren't on show yet", !press!.Component!.gameObject!.activeInHierarchy);
        Wrist.Click(page.Opener.Component!);
        await GameTask.Seconds(1);
        check("the page is on show", press.Component!.gameObject!.activeInHierarchy && !page.Opener.Component!.gameObject!.activeInHierarchy);
        check("the number is hidden while its switch is off", pull!.Sides is { } s && !s.More.gameObject!.activeInHierarchy);
        photo("page");
        await GameTask.Seconds(0.5f);

        heard.Clear();
        Wrist.Click(on!.Component!);
        await GameTask.Seconds(0.3f);
        check("and shown when it is on", pull.Sides!.Value.More.gameObject!.activeInHierarchy);
        Wrist.Click(pull.Sides.Value.More);
        Wrist.Click(pull.Sides.Value.More);
        Wrist.Click(pull.Sides.Value.Less);
        Wrist.Click(speed!.Sides!.Value.More);
        Wrist.Click(speed.Sides.Value.More);
        Wrist.Click(speed.Sides.Value.Less);
        Wrist.Click(press.Component!);
        check($"heard: {string.Join(", ", heard)}", string.Join(", ", heard) == "on True, pull 1.25, pull 1.5, pull 1.25, speed 2, speed 0, speed 2, pressed");
        check($"saved: {saved.Get("page_on")} {saved.Get("page_pull")} {saved.Get("page_speed")}", saved.GetBool("page_on", false) && saved.GetFloat("page_pull", 0) == 1.25f && saved.Get("page_speed") == "Fast");
        for (int i = 0; i < 6; i++) Wrist.Click(pull.Sides.Value.More);
        check($"it stops at the most: {pull.Value}", pull.Value == 2);
        saved.Set("page_pull", 0.6f);
        saved.Set("page_speed", "Slow");
        check($"it follows the file: {pull.Value} {speed.Value}", pull.Value == 0.6f && speed.Value == "Slow");
        Wrist.Click(pull.Sides.Value.More);
        check($"from in between to the next step: {pull.Value}", pull.Value == 0.75f);
        int before = asked;
        await GameTask.Seconds(1.2f);
        check($"live text: asked {asked - before} times in 1.2 s, '{live!.Label}'", asked - before is >= 1 and <= 4 && live.Label == $"Asked {asked} times.");
        photo("page2");
        await GameTask.Seconds(0.5f);
        Log.Info("the page:");
        Wrist.Tree(press.Component!.transform!.parent!.parent!.parent!.parent!.parent!, 1, 7);

        // Its own Back, at the top.
        ReactiveButton back = Wrist.Below<ReactiveButton>(press.Component.transform!.parent!.parent!.parent!.parent!.parent!.gameObject!)[0];
        Wrist.Click(back);
        await GameTask.Seconds(0.3f);
        check("Back goes to the list of mods", page.Opener.Component!.gameObject!.activeInHierarchy && !press.Component.gameObject!.activeInHierarchy);
        check("still one page", page.Opener.Component.transform!.parent!.childCount == 1);
    }
}
