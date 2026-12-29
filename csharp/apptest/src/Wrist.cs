using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.SharedUI;
using State = H3Game.Footlong.WristMenuStateHandler_WristMenuState;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// WristMenu: opens the menu in front of the player, goes to the Mods page and presses what we put there.
static class Wrist
{
    // The open menu while its Mods page is on show, from about 2 to 8 seconds after Run. Its front is the
    // side that its forward points away from.
    public static UnityEngine.GameObject? Shown;

    static readonly List<string> heard = [];
    static WristButton? press, off, hidden, sometimes;
    static WristSwitch? free, saved;

    public static void Listen()
    {
        WristMenu.Title = "App test";
        press = WristMenu.Button("Press me", () => heard.Add("pressed"));
        free = WristMenu.Switch("Low gravity", false, on => heard.Add($"gravity {on}"));
        saved = WristMenu.Switch("Saved one", "wrist_test", true, on => heard.Add($"saved {on}"));
        WristMenu.Button("Throws", () => throw new InvalidOperationException("on purpose, on the wrist menu"));
        off = WristMenu.Button("Can't press this", () => heard.Add("disabled button"));
        off.Enabled = false;
        hidden = WristMenu.Button("This must not show", () => { });
        hidden.Visible = false;
        sometimes = WristMenu.Button("Only in low gravity", () => { });
        sometimes.ShownWhen = () => free!.Value;
        for (int i = 1; i <= 8; i++) WristMenu.Button($"Number {i}, with a longer text", () => { });
    }

    public static void Run(Action<string, bool> check)
    {
        WristMenuManager[] all = GameObjects.All<WristMenuManager>(true);
        foreach (WristMenuManager m in all)
            Log.Info($"wrist menu {m.name} under {m.transform!.root!.name}, on {m.isActiveAndEnabled}, player's {m.transform.IsChildOf(Player.I!.transform)}, hand {m.menuHand}, open {m.open}, open part {m.wristMenuOpen?.name} active {m.wristMenuOpen?.activeInHierarchy}");
        check($"one wrist menu: {all.Length}", all.Length == 1);
        WristMenuManager menu = all.First(m => m.wristMenuOpen != null);
        UnityEngine.GameObject open = menu.wristMenuOpen!;
        WristMenuStateHandler handler = open.GetComponentInChildren<WristMenuStateHandler>(true)!;
        State before = handler._currentState;
        Log.Info($"pages: {string.Join(", ", handler._pages!.Select(p => $"{p?.name} {p?.State}"))}; now {before}");
        Log.Info("the wrist menu as the game made it:");
        Tree(open.transform!, 0);

        Open(menu, Player.I!.Head!);
        GameLoop.After(1.5f, () => Guard(menu, check, () =>
        {
            check($"open: {menu.open}, {menu.openAnimT:0.00}, {WristMenu.IsOpen}, scale {open.transform!.lossyScale.x}", menu.open && open.activeInHierarchy && WristMenu.IsOpen);
            Log.Info("pages, laid out:");
            foreach (WristMenuPage? p in handler._pages!) Tree(p!.transform!, 1);
            WristMenuPage[] mods = handler._pages!.Where(p => p!.State == WristMenu.ModsState).ToArray()!;
            check($"Mods pages: {mods.Length}", mods.Length == 1 && !mods[0].gameObject!.activeSelf);
            WristMenuStateButton opener = Buttons(open).Single(b => b._wristMenuState == WristMenu.ModsState);
            Log.Info("the row of page buttons, with ours:");
            Tree(opener.transform!.parent!.parent!, 1);
            Click(opener.GetComponent<ReactiveButton>()!);
            Shown = open;
            GameLoop.After(0.7f, () => Guard(menu, check, () => Press(menu, handler, mods[0], before, check)));
        }));
    }

    static void Press(WristMenuManager menu, WristMenuStateHandler handler, WristMenuPage page, State before, Action<string, bool> check)
    {
        check($"on page {handler._currentState}: {string.Join(", ", handler._pages!.Select(p => $"{p!.name} {p.gameObject!.activeSelf}"))}",
            handler._currentState == WristMenu.ModsState && handler._pages!.All(p => p!.gameObject!.activeSelf == (p == page)));
        Vector3 at = page.transform!.localPosition, scale = page.transform.localScale;
        check($"page at {at}, scale {scale}", at == new Vector3(0, 0, 0) && scale == new Vector3(1, 1, 1));
        ReactiveButton button = press!.Component!;
        Rect size = new UnityEngine.RectTransform(button.transform!).rect;
        check($"button {size.width:0.#} x {size.height:0.#}, active {button.gameObject!.activeInHierarchy}", size.width > 0 && size.height > 0 && button.gameObject.activeInHierarchy);
        check("the hidden one is hidden, the disabled one disabled", !hidden!.Component!.gameObject!.activeSelf && off!.Component!.Disabled);

        heard.Clear();
        bool was = free!.Value, wasSaved = saved!.Value;
        bool seen = sometimes!.Component!.gameObject!.activeSelf;
        Click(button);
        Click(free.Component!);
        Click(saved.Component!);
        Click(off!.Component!);
        // Its error must be logged and go no further.
        Click(Below<ReactiveButton>(page.gameObject!).First(b => b.name == "Throws"));
        string expect = $"pressed, gravity {!was}, saved {!wasSaved}";
        check($"heard: {string.Join(", ", heard)}", string.Join(", ", heard) == expect);
        check($"saved: {Config.Shared(ModData.Combine("apptest.cfg")).Get("wrist_test")}", Config.Shared(ModData.Combine("apptest.cfg")).GetBool("wrist_test", wasSaved) == !wasSaved);
        press.Label = "Pressed";
        // As when another player object appears, or another mod with this library looks.
        WristMenu.Forget();
        GameLoop.After(0.5f, () => Guard(menu, check, () =>
        {
            string Text(WristItem i) => i.Component!.GetComponentInChildren<H3Game.TMPro.TMP_Text>()!.text!;
            check($"texts: {Text(press)}, {Text(free)}", Text(press) == "Pressed" && Text(free).Contains("On") == free.Value);
            check($"ShownWhen: {seen} at {was}, {sometimes.Component!.gameObject!.activeSelf} at {free.Value}",
                seen == was && sometimes.Component.gameObject.activeSelf == free.Value && free.Value != was);
            check("still one page and one of each button", press.Component == button && handler._pages!.Count(p => p!.State == WristMenu.ModsState) == 1
                && Buttons(menu.wristMenuOpen!).Count(b => b._wristMenuState == WristMenu.ModsState) == 1 && Below<ReactiveButton>(page.transform!.Find("H3Lib Scroll/Viewport/Content/H3Lib apptest")!.gameObject!).Count == 15);
            Log.Info("the Mods page:");
            Tree(page.transform!, 1, 9);

            // Back as it was. The test's buttons stay, for as long as the game runs.
            press.Label = "Press me";
            free.Value = was;
            Click(saved.Component!);
            GameLoop.After(5, () => Guard(menu, check, () =>
            {
                Click(Buttons(menu.wristMenuOpen!).First(b => b._wristMenuState == before).GetComponent<ReactiveButton>()!);
                check($"another page again: {handler._currentState}", handler._currentState == before);
                Shown = null;
                WristMenu.Close();
                GameLoop.After(1, () => check($"closed, and back on the hand: {menu.open}, {menu.worldLocked}", !WristMenu.IsOpen && !menu.worldLocked && !menu.wristMenuOpen!.activeInHierarchy));
            }));
        }));
    }

    // Closes the menu if the test fails halfway.
    static void Guard(WristMenuManager menu, Action<string, bool> check, Action step)
    {
        try
        {
            step();
        }
        catch (Exception e)
        {
            Log.Error("wrist menu test", e);
            check("wrist menu test ran to the end", false);
            Shown = null;
            menu.CloseWristMenu();
        }
    }

    // As the game does when the player takes the menu off the wrist and leaves it in the air, half a meter
    // in front of the eyes. On the wrist it closes as soon as the hand is turned away.
    internal static void Open(WristMenuManager menu, UnityEngine.Transform head)
    {
        UnityEngine.Transform t = menu.wristMenuOpen!.transform!;
        Vector3 ahead = head.forward;
        float flat = MathF.Max(0.1f, MathF.Sqrt(ahead.x * ahead.x + ahead.z * ahead.z));
        Vector3 at = head.position + new Vector3(ahead.x / flat, 0, ahead.z / flat) * 0.5f;
        menu.worldLockedUIRoot!.SetActive(true);
        menu.nonWorldLockedUIRoot!.SetActive(false);
        t.SetParent(null, true);
        t.position = at;
        t.LookAt(at + (at - head.position));
        menu.worldLockedPos = at;
        menu.worldLockedRot = t.rotation;
        menu.worldLockedForward = t.forward;
        menu.worldLockedIsClosing = false;
        menu.worldLocked = true;
        menu.open = true;
        Log.Info($"opening the wrist menu at {at}, head at {head.position}, it closes {menu.worldLockedMaxDistance} m away");
    }

    // What the game's pointers call. It doesn't look at the pointer's data.
    internal static void Click(ReactiveButton button) => button.OnPointerClick(null);

    internal static List<WristMenuStateButton> Buttons(UnityEngine.GameObject open) => Below<WristMenuStateButton>(open);

    internal static unsafe List<T> Below<T>(UnityEngine.GameObject o, bool below = true) where T : UnityEngine.Component, IWrapper<T>
    {
        nint array = o.GetComponentsInternal(T.GameClass.TypeObject, true, below, true, false, 0);
        return Enumerable.Range(0, (int)Il2Cpp.ArrayLength(array)).Select(i => T.From(Il2Cpp.ArrayData<nint>(array)[i])!).ToList();
    }

    internal static void Tree(UnityEngine.Transform t, int depth, int most = 7)
    {
        string size = "";
        if (t.Class == UnityEngine.RectTransform.GameClass)
        {
            Rect r = new UnityEngine.RectTransform(t).rect;
            size = $" {r.width:0.##}x{r.height:0.##}";
        }
        Vector3 at = t.localPosition;
        var parts = Below<UnityEngine.Component>(t.gameObject!, false).Select(c => c.Class.Name).Where(n => n is not ("RectTransform" or "Transform" or "CanvasRenderer"));
        string text = t.GetComponent<H3Game.TMPro.TMP_Text>() is { } tmp ? $" '{tmp.text}' {tmp.fontSize:0.##}" : "";
        string sprite = t.GetComponent<UnityEngine.UI.Image>()?.sprite is { } s ? $" [{s.name}]" : "";
        Log.Info($"{new string(' ', depth * 2)}{(t.gameObject!.activeSelf ? "" : "(off) ")}{t.name}{size} at {at.x:0.##}, {at.y:0.##}, {at.z:0.##}: {string.Join(", ", parts)}{text}{sprite}");
        if (depth >= most)
        {
            if (t.childCount > 0) Log.Info($"{new string(' ', depth * 2 + 2)}... {t.childCount} more");
            return;
        }
        for (int i = 0; i < t.childCount; i++) Tree(t.GetChild(i)!, depth + 1, most);
    }
}
