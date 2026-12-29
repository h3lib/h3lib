using System;
using System.Collections.Generic;
using System.Linq;
using H3Game.Footlong;
using H3Game.Footlong.SharedUI;
using H3Game.TMPro;
using H3Lib.Unity;
using GameUI = H3Game.UnityEngine.UI;
using Math = System.Math;
using State = H3Game.Footlong.WristMenuStateHandler_WristMenuState;
using UnityEngine = H3Game.UnityEngine;

namespace H3Lib;

// Buttons and switches on the wrist menu, which the player has with them in every scene. They are on a
// page of their own, behind a "Mods" button in the menu, under the name of your mod.
//
//   WristMenu.Button("Give me an AK", () => GameItems.SpawnInFront(GameItems.Find("AK74")!));
//   WristMenu.Switch("Low gravity", false, on => ...);
//   WristSwitch god = WristMenu.Switch("God mode", "god_mode", false);   // remembers itself; if (god.Value) ...
//   WristPage page = WristMenu.Page("My Mod");                           // a page of settings; see WristPage
//
// Call these from anywhere, OnLoad included, once: they come back by themselves when the player goes to
// another scene. Your function runs on Unity's thread.
public static partial class WristMenu
{
    // The heading above your buttons. Change it in OnLoad; the default is the mod's id.
    public static string Title
    {
        get => ModIdentity.Current.Title;
        set => ModIdentity.Current.Title = value;
    }

    public static WristButton Button(string label, Action onClick) => Add(new WristButton(label, onClick));

    public static WristSwitch Switch(string label, bool value, Action<bool>? onChange = null) => Add(new WristSwitch(label, value, onChange));

    // One that keeps its value under key in a settings file: <ModData>/<mod id>.cfg, or for example your
    // vendo app's (its SettingsFile). def is used until there is one.
    public static WristSwitch Switch(string label, string key, bool def, Action<bool>? onChange = null, string? file = null)
    {
        Config settings = SettingsOf(ModIdentity.Current, file);
        WristSwitch made = Switch(label, settings.GetBool(key, def), on => { settings.Set(key, on); onChange?.Invoke(on); });
        settings.Watch(key, () => { made.Value = settings.GetBool(key, def); return true; });
        return made;
    }

    internal static Config SettingsOf(ModIdentity mod, string? file)
    {
        string path = ModData.Combine(file ?? mod.Id + ".cfg");
        lock (adding) if (!files.Contains(path)) files = [.. files, path];
        return Config.Shared(path);
    }

    // A page for your settings, with its own button on the Mods page. title: what is on that button; without it, Title.
    // file: where its settings are kept, <mod id>.cfg if you don't say.
    public static WristPage Page(string? title = null, string? file = null)
    {
        ModIdentity mod = ModIdentity.Current;
        var page = new WristPage(title ?? mod.Title, mod, file);
        lock (adding) pages = [.. pages, page];
        Add(page.Opener);
        return page;
    }

    // These two on Unity's thread only.
    public static bool IsOpen => Ui.IsAlive(manager) && new WristMenuManager(manager!.Target).open;

    public static void Close()
    {
        if (Ui.IsAlive(manager)) new WristMenuManager(manager!.Target).CloseWristMenu();
    }

    // --- keeping them in the menu --------------------------------------------------------------------

    static readonly object adding = new();
    static volatile WristItem[] items = [];
    static volatile string[] files = [];
    static volatile WristPage[] pages = [];
    static volatile bool changed;

    static GcHandle? manager;    // of the menu we have found
    static nint menuSeen;        // the same, to compare only
    static int wait, nextWait = 1, framesOpen;
    static bool broken;

    static T Add<T>(T item) where T : WristItem
    {
        bool first;
        lock (adding)
        {
            first = items.Length == 0;
            item.Mod = ModIdentity.Current;
            items = [.. items, item];
        }
        changed = true;
        if (!first) return item;
        GameLoop.WhenPlayerAppears(_ => Forget());
        GameLoop.EveryFrame(Look);
        return item;
    }

    internal static void Changed() => changed = true;

    // Looks for the menu again. What is in it already stays, if it is still the same one.
    internal static void Forget()
    {
        manager?.Dispose();
        manager = null;
        wait = 0;
        nextWait = 1;
        changed = true;
    }

    static void Look()
    {
        if (!Ui.IsAlive(manager) && !FindMenu()) return;
        if (broken) return;
        try
        {
            var menu = new WristMenuManager(manager!.Target);
            // Not before it is open: until then the game hasn't worked out where everything goes.
            if (menu.wristMenuOpen is not { activeInHierarchy: true })
            {
                framesOpen = 0;
                return;
            }
            if (++framesOpen < 3) return;
            foreach (string file in files) Config.Shared(file);   // notices changes made elsewhere
            foreach (WristItem item in items) item.AskShown();
            foreach (WristPage page in pages) page.Look(framesOpen);
            if (!changed) return;
            changed = false;
            WristItem[] all = items;
            WristPage[] own = pages;
            if (all.Any(i => !Ui.IsAlive(i.Placed)) || own.Any(p => p.Items.Any(i => !Ui.IsAlive(i.Placed)))) Place(menu, all, own);
            foreach (WristItem item in all) item.Refresh();
            foreach (WristPage page in own)
                foreach (WristItem item in page.Items) item.Refresh();
        }
        catch (Exception e)
        {
            broken = true;
            Log.Error("adding to the wrist menu; leaving this one alone", e);
        }
    }

    static bool FindMenu()
    {
        if (--wait > 0) return false;
        WristMenuManager? found = GameObjects.All<WristMenuManager>(true).FirstOrDefault(m => m.wristMenuOpen != null);
        if (found == null)
        {
            // Looking is slow, so less and less often, until there is another player.
            wait = nextWait;
            nextWait = Math.Min(nextWait * 2, 1000);
            return false;
        }
        manager?.Dispose();
        manager = GcHandle.Weak(found);
        framesOpen = 0;
        changed = true;
        if (found.Ptr != menuSeen)
        {
            menuSeen = found.Ptr;
            broken = false;
            foreach (WristItem item in items) item.TakeOut();
            foreach (WristPage page in pages) page.TakeOut();
        }
        return true;
    }

    // --- building ------------------------------------------------------------------------------------
    //
    // The menu has pages, each with a number (its state), and buttons that show the page with their number.
    // We add a page and a button with a number the game doesn't use. All mods share them: some have their own
    // copy of this library, and the first to come makes the page. So the number, and the names on the way to
    // Content, must stay the same in later versions.

    internal const State ModsState = (State)1000;
    const string ContentPath = "H3Lib Scroll/Viewport/Content";

    static void Place(WristMenuManager menu, WristItem[] all, WristPage[] own)
    {
        UnityEngine.GameObject open = menu.wristMenuOpen!;
        WristMenuStateHandler handler = open.GetComponentInChildren<WristMenuStateHandler>(true) ?? menu.GetComponentInChildren<WristMenuStateHandler>(true)
            ?? throw new InvalidOperationException("the wrist menu has no pages");
        List<WristMenuPage> pages = handler._pages!.Where(p => p != null).Select(p => p!).ToList();
        WristMenuPage? ours = pages.Find(p => p.State == ModsState);
        pages.RemoveAll(p => p.State == ModsState);
        WristMenuPage model = pages.Find(p => p.Class == WristMenuScenePage.GameClass) ?? pages[0];
        ReactiveButton button = FindModel(pages.OrderBy(p => p == model ? 0 : 1).Select(p => p.gameObject!).Append(open), ours?.transform);

        // Copies are made in here. It is switched off, so nothing in them runs until they are ready.
        UnityEngine.GameObject workshop = Ui.NewObject("H3Lib workshop", model.transform!.parent!);
        workshop.SetActive(false);
        try
        {
            if (ours == null)
            {
                ours = MakePage(model, open, workshop);
                UnityEngine.GameObject opener = MakeOpener(handler, open, workshop);
                // Both worked, so now they can go in.
                ours.transform!.SetParent(model.transform!.parent, false);
                PutLast(opener, handler, open);
                handler._pages!.Add(ours);
                Log.Info("made the wrist menu's Mods page");
            }
            UnityEngine.Transform content = ours.transform!.Find(ContentPath) ?? throw new InvalidOperationException($"the Mods page has no {ContentPath}");
            foreach (WristItem item in all)
            {
                if (Ui.IsAlive(item.Placed)) continue;
                ReactiveButton made = CopyButton(button, workshop);
                made.gameObject!.name = item.Label;
                item.Put(made);
                made.transform!.SetParent(item.OpensPage ? Section(content, button, workshop, SettingsSection, "Settings", first: true)
                    : Section(content, button, workshop, "H3Lib " + item.Mod!.Id, item.Mod.Title), false);
            }
            foreach (WristPage page in own) PlacePage(page, ours.transform!, open, button, workshop);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(workshop);
        }
    }

    // A plain button with a text, to copy: from the first of these places that has one.
    static ReactiveButton FindModel(IEnumerable<UnityEngine.GameObject> places, UnityEngine.Transform? notIn)
    {
        foreach (UnityEngine.GameObject place in places)
        {
            List<ReactiveButton> found = Below<ReactiveButton>(place).Where(b => b.GetComponentInChildren<TMP_Text>(true) != null
                && b.GetComponent<WristMenuStateButton>() == null && (notIn == null || !b.transform!.IsChildOf(notIn))).ToList();
            // One the game has laid out has a size.
            if (found.Count > 0) return found.Find(b => SizeOf(b.transform!) is { width: > 0, height: > 0 }) ?? found[0];
        }
        throw new InvalidOperationException("the wrist menu has no button to copy");
    }

    // The scene page without its contents, so only what is behind them, and an empty list on it.
    static WristMenuPage MakePage(WristMenuPage model, UnityEngine.GameObject open, UnityEngine.GameObject workshop)
    {
        Rect area = AreaOf(model.transform!);
        var copy = new WristMenuPage(UnityEngine.Object.Instantiate(model, workshop.transform, false)!);
        UnityEngine.GameObject go = copy.gameObject!;
        go.name = "H3Lib Mods";
        go.SetActive(false);
        UnityEngine.Object.DestroyImmediate(copy);
        KeepBackground(go.transform!, area);
        RemoveScripts(go, layouts: true);
        var page = go.AddComponent<WristMenuPage>();
        page.State = ModsState;
        page._closedSize = model._closedSize;
        page._closedPosition = model._closedPosition;

        MakeScroll(go.transform!, open, area, area.width * 0.92f, area.height * 0.92f, area.height * 0.04f);
        Log.Info($"wrist menu page copied from {model.name}, {area.width:0.##} x {area.height:0.##} units");
        return page;
    }

    // A list that scrolls, of this size, in the middle of area. Gives what its rows go in.
    static UnityEngine.Transform MakeScroll(UnityEngine.Transform parent, UnityEngine.GameObject open, Rect area, float wide, float high, float gap)
    {
        // Invisible, but it catches drags that start between buttons.
        GameUI.Image back = Ui.NewImage("H3Lib Scroll", parent, new Color(0, 0, 0, 0));
        var rect = new UnityEngine.RectTransform(back.transform!);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(wide, high);
        rect.localPosition = new Vector3(area.x + area.width / 2, area.y + area.height / 2, 0);
        var scroll = back.gameObject!.AddComponent<GameUI.ScrollRect>();
        UnityEngine.GameObject viewport = Ui.NewObject("Viewport", back.transform!);
        viewport.AddComponent<GameUI.RectMask2D>();
        scroll.viewport = new UnityEngine.RectTransform(viewport.transform!);
        scroll.horizontal = false;
        scroll.movementType = GameUI.ScrollRect_MovementType.Clamped;

        UnityEngine.GameObject content = Ui.NewObject("Content", viewport.transform!);
        var top = new UnityEngine.RectTransform(content.transform!);
        top.anchorMin = new Vector2(0, 1);
        top.anchorMax = top.pivot = new Vector2(1, 1);
        top.anchoredPosition = top.sizeDelta = new Vector2(0, 0);
        var layout = content.AddComponent<GameUI.VerticalLayoutGroup>();
        Ui.Arrange(layout);
        layout.spacing = gap;
        content.AddComponent<GameUI.ContentSizeFitter>().verticalFit = GameUI.ContentSizeFitter_FitMode.PreferredSize;
        scroll.content = top;

        GameUI.ScrollRect? other = Below<GameUI.ScrollRect>(open).Find(s => s.verticalScrollbar != null);
        if (other != null)
        {
            scroll.scrollSensitivity = other.scrollSensitivity;
            GameUI.Scrollbar bar = other.verticalScrollbar!;
            float width = SizeOf(bar.transform!).width is > 0 and var w && w < wide * 0.11f ? w : wide * 0.033f;
            var barCopy = new GameUI.Scrollbar(UnityEngine.Object.Instantiate(bar, back.transform!, false)!);
            RemoveScripts(barCopy.gameObject!, layouts: false);
            var side = new UnityEngine.RectTransform(barCopy.transform!);
            side.anchorMin = new Vector2(1, 0);
            side.anchorMax = side.pivot = new Vector2(1, 1);
            side.anchoredPosition = new Vector2(wide * 0.043f, 0);   // in the margin
            side.sizeDelta = new Vector2(width, 0);
            barCopy.gameObject!.SetActive(true);
            scroll.verticalScrollbar = barCopy;
            scroll.verticalScrollbarVisibility = GameUI.ScrollRect_ScrollbarVisibility.AutoHide;
        }
        return top;
    }

    // One mod's part of the page: its name and below that a grid. Gives the grid.
    static UnityEngine.Transform Section(UnityEngine.Transform content, ReactiveButton button, UnityEngine.GameObject workshop, string name, string heading, bool first = false)
    {
        if (content.Find(name) is { } there) return there.Find("Grid")!;

        var view = new UnityEngine.RectTransform(content.parent!.parent!).rect;
        Rect size = SizeOf(button.transform!);
        (float letters, float height, float gap) = Measure(button, view.height);
        // As many next to each other as in the game's page, but room for some words on each.
        int columns = size.width > height * 2 ? Math.Clamp((int)((view.width + gap) / (size.width + gap)), 1, 3) : 2;

        UnityEngine.GameObject section = Ui.NewObject(name, workshop.transform!);
        var layout = section.AddComponent<GameUI.VerticalLayoutGroup>();
        Ui.Arrange(layout);
        layout.spacing = gap;
        CopyText(button, section.transform!, "Title", Math.Min(letters, height * 0.5f)).text = heading;

        UnityEngine.GameObject grid = Ui.NewObject("Grid", section.transform!);
        var cells = grid.AddComponent<GameUI.GridLayoutGroup>();
        cells.cellSize = new Vector2((view.width - gap * (columns - 1)) / columns, height);
        cells.spacing = new Vector2(gap, gap);
        cells.constraint = GameUI.GridLayoutGroup_Constraint.FixedColumnCount;
        cells.constraintCount = columns;
        section.transform!.SetParent(content, false);
        if (first) section.transform.SetSiblingIndex(0);
        Log.Info($"buttons on the wrist menu copied from {button.name}, {size.width:0.##} x {size.height:0.##}, letters {letters:0.##}; ours {columns} x {cells.cellSize.x:0.##} x {height:0.##}");
        return grid.transform!;
    }

    // How large the letters and buttons are, and what is between them.
    static (float Letters, float Height, float Gap) Measure(ReactiveButton button, float viewHeight)
    {
        TMP_Text label = button.GetComponentInChildren<TMP_Text>(true)!;
        float letters = label.enableAutoSizing ? label.fontSizeMax : label.fontSize;
        float height = SizeOf(button.transform!).height is var h && h > letters ? h : letters * 2.2f;
        if (height > viewHeight / 4) height = viewHeight / 5;
        return (letters, height, height * 0.15f);
    }

    static TMP_Text CopyText(ReactiveButton button, UnityEngine.Transform parent, string name, float letters)
    {
        var text = new TMP_Text(UnityEngine.Object.Instantiate(button.GetComponentInChildren<TMP_Text>(true)!, parent, false)!);
        text.name = name;
        RemoveScripts(text.gameObject!, layouts: true);
        text.gameObject!.SetActive(true);
        text.enableAutoSizing = false;
        text.fontSize = letters;
        text.alignment = TextAlignmentOptions.Left;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        return text;
    }

    static ReactiveButton CopyButton(ReactiveButton model, UnityEngine.GameObject workshop)
    {
        var copy = new ReactiveButton(UnityEngine.Object.Instantiate(model, workshop.transform, false)!);
        UnityEngine.GameObject go = copy.gameObject!;
        Clean(go);
        if (go.GetComponent<GameUI.ContentSizeFitter>() is { } fitter) UnityEngine.Object.DestroyImmediate(fitter);
        // Only the text says what it does, not the game's little picture.
        float width = SizeOf(model.transform!).width;
        foreach (GameUI.Image image in Pictures(go))
            if (SizeOf(image.transform!).width < width * 0.6f) image.gameObject!.SetActive(false);
        return copy;
    }

    // The button that opens the page: a copy of one that opens another.
    static UnityEngine.GameObject MakeOpener(WristMenuStateHandler handler, UnityEngine.GameObject open, UnityEngine.GameObject workshop)
    {
        List<WristMenuStateButton> all = Below<WristMenuStateButton>(open);
        if (all.Count == 0) throw new InvalidOperationException("the wrist menu has no buttons for its pages");
        WristMenuStateButton model = all.Find(b => b._wristMenuState == State.Scene) ?? all[^1];
        UnityEngine.Transform whole = Whole(model, open);
        var copy = new UnityEngine.GameObject(UnityEngine.Object.Instantiate(whole.gameObject, workshop.transform, false)!);
        copy.name = "H3Lib Mods button";
        if (copy.GetComponentInChildren<WristMenuCountBubble>(true) is { } bubble) UnityEngine.Object.DestroyImmediate(bubble.gameObject);
        Clean(copy);
        WristMenuStateButton button = copy.GetComponentInChildren<WristMenuStateButton>(true)!;
        button._wristMenuState = ModsState;
        button._wristMenuStateHandler = handler;

        List<GameUI.Image> pictures = Pictures(copy);
        TMP_Text? text = copy.GetComponentInChildren<TMP_Text>(true);
        if (text != null)
        {
            SetText(text, text.text is { Length: > 0 } old && old == old.ToUpperInvariant() ? "MODS" : "Mods");
            foreach (GameUI.Image picture in pictures) picture.gameObject!.SetActive(false);
        }
        else
        {
            GameUI.Image picture = pictures.LastOrDefault() ?? copy.GetComponentInChildren<GameUI.Image>(true)
                ?? throw new InvalidOperationException("the wrist menu's page buttons have no text and no picture");
            picture.sprite = VendoIcon.FromText("MODS");
            picture.preserveAspect = true;
        }
        copy.SetActive(true);
        Log.Info($"wrist menu button copied from {whole.name}, with {(text != null ? "text" : "picture")}, {pictures.Count} pictures");
        return copy;
    }

    // The object that stands for this button in the row of page buttons: itself, or what it is wrapped in.
    static UnityEngine.Transform Whole(WristMenuStateButton button, UnityEngine.GameObject open)
    {
        UnityEngine.Transform t = button.transform!;
        while (t.parent is { } parent && parent != open.transform && Below<WristMenuStateButton>(parent.gameObject!).Count < 2) t = parent;
        // The only one there is.
        return t.parent == open.transform && Below<WristMenuStateButton>(open).Count < 2 ? button.transform! : t;
    }

    static void PutLast(UnityEngine.GameObject opener, WristMenuStateHandler handler, UnityEngine.GameObject open)
    {
        List<UnityEngine.Transform> row = Below<WristMenuStateButton>(open).Where(b => b._wristMenuState != ModsState)
            .Select(b => Whole(b, open)).Where(t => t.gameObject!.activeSelf).ToList();
        UnityEngine.Transform last = row.Count > 0 ? row[^1] : Whole(Below<WristMenuStateButton>(open)[0], open);
        opener.transform!.SetParent(last.parent, false);
        opener.transform.SetSiblingIndex(last.GetSiblingIndex() + 1);
        if (last.parent!.GetComponent<GameUI.LayoutGroup>() != null) return;
        // Nothing arranges them, so go on at the same distance.
        Vector3 step = row.Count > 1 && row[^2].parent == last.parent ? last.localPosition - row[^2].localPosition : new Vector3(0, -SizeOf(last).height, 0);
        opener.transform.localPosition = last.localPosition + step;
        Log.Info($"wrist menu button put at {opener.transform.localPosition}, after {last.localPosition}");
    }

    // --- copies of the game's objects ------------------------------------------------------------------

    static List<T> Below<T>(UnityEngine.GameObject o) where T : UnityEngine.Component, IWrapper<T> => Components<T>(o, true);

    static unsafe List<T> Components<T>(UnityEngine.GameObject o, bool below) where T : UnityEngine.Component, IWrapper<T>
    {
        nint array = o.GetComponentsInternal(T.GameClass.TypeObject, true, below, true, false, 0);
        var list = new List<T>();
        for (int i = 0; i < (int)Il2Cpp.ArrayLength(array); i++)
            if (T.From(Il2Cpp.ArrayData<nint>(array)[i]) is { } c) list.Add(c);
        return list;
    }

    static bool Is(Il2CppClass c, Il2CppClass kind)
    {
        for (; !c.IsNull; c = c.Parent)
            if (c == kind) return true;
        return false;
    }

    static Rect SizeOf(UnityEngine.Transform t) => t.Class == UnityEngine.RectTransform.GameClass ? new UnityEngine.RectTransform(t).rect : default;

    // Takes out what the game's button did, but not how it looks and sounds.
    static void Clean(UnityEngine.GameObject go)
    {
        foreach (UnityEngine.Transform t in Below<UnityEngine.Transform>(go)) RemoveScripts(t.gameObject!, layouts: false);
        foreach (ReactiveButton b in Below<ReactiveButton>(go)) b.OnClick = new(NewEvent(UnityEngine.Events.UnityEvent.GameClass));
        foreach (GameUI.Button b in Below<GameUI.Button>(go)) b.m_OnClick = new(NewEvent(GameUI.Button_ButtonClickedEvent.GameClass));
    }

    static nint NewEvent(Il2CppClass type)
    {
        nint made = type.New();
        type.Method(".ctor").Invoke(made);
        return made;
    }

    // The game's own scripts, except those that make a button work. Its translations would put the old
    // text back.
    static void RemoveScripts(UnityEngine.GameObject go, bool layouts)
    {
        List<UnityEngine.Component> all = Components<UnityEngine.Component>(go, false);
        all.Reverse();   // the later ones may need the earlier ones
        foreach (UnityEngine.Component c in all)
        {
            Il2CppClass type = c.Class;
            bool script = type.Namespace.StartsWith("Footlong") && !Is(type, GameUI.Graphic.GameClass)
                && type != ReactiveButton.GameClass && type != WristMenuButton.GameClass && type != WristMenuStateButton.GameClass;
            bool layout = layouts && (Is(type, GameUI.LayoutGroup.GameClass) || type == GameUI.ContentSizeFitter.GameClass
                || type == GameUI.ScrollRect.GameClass || type == GameUI.LayoutElement.GameClass);
            if (script || layout || type.Namespace == "I2.Loc" || type == UnityEngine.EventSystems.EventTrigger.GameClass)
                UnityEngine.Object.DestroyImmediate(c);
        }
    }

    // The pictures on a button, without its background and the frames that light up.
    static List<GameUI.Image> Pictures(UnityEngine.GameObject go)
    {
        var frames = new List<UnityEngine.Transform>();
        foreach (nint b in Below<WristMenuButton>(go).Select(b => b.Ptr))
        {
            var button = new WristMenuButton(b);
            frames.Add(button.transform!);
            if (button.Outline?.transform is { } outline) frames.Add(outline);
            if (button.Fill?.transform is { } fill) frames.Add(fill);
        }
        frames.AddRange(Below<ReactiveButton>(go).Select(b => b.transform!));
        return Below<GameUI.Image>(go).Where(i => i.sprite != null && i.transform != go.transform && !frames.Contains(i.transform!)).ToList();
    }

    // Takes away everything but pictures that fill most of the page.
    static void KeepBackground(UnityEngine.Transform t, Rect area)
    {
        for (int i = t.childCount - 1; i >= 0; i--)
        {
            UnityEngine.Transform child = t.GetChild(i)!;
            UnityEngine.GameObject go = child.gameObject!;
            bool picture = go.GetComponent<GameUI.Graphic>() != null;
            Rect size = SizeOf(child);
            bool large = size.width >= area.width * 0.6f && size.height >= area.height * 0.6f;
            if (go.GetComponent<TMP_Text>() == null && go.GetComponent<GameUI.Selectable>() == null && go.GetComponent<ReactiveButton>() == null && (large || !picture))
            {
                KeepBackground(child, area);
                if (picture || child.childCount > 0)
                {
                    RemoveScripts(go, layouts: true);
                    continue;
                }
            }
            UnityEngine.Object.DestroyImmediate(go);
        }
    }

    // Where a page's contents are, in its own units: its own size, or where its pictures are if that is
    // not set.
    static Rect AreaOf(UnityEngine.Transform page)
    {
        float left = float.MaxValue, bottom = float.MaxValue, right = float.MinValue, top = float.MinValue;
        foreach (GameUI.Graphic g in Below<GameUI.Graphic>(page.gameObject!))
        {
            UnityEngine.Transform t = g.transform!;
            Rect r = SizeOf(t);
            if (t == page || r.width <= 0 || r.height <= 0) continue;
            (float x0, float y0, float x1, float y1) = (r.x, r.y, r.x + r.width, r.y + r.height);
            for (; t != page; t = t.parent!)
            {
                Vector3 at = t.localPosition, scale = t.localScale;
                (x0, x1, y0, y1) = (at.x + x0 * scale.x, at.x + x1 * scale.x, at.y + y0 * scale.y, at.y + y1 * scale.y);
            }
            (left, right, bottom, top) = (Math.Min(left, x0), Math.Max(right, x1), Math.Min(bottom, y0), Math.Max(top, y1));
        }
        Rect own = SizeOf(page);
        Rect used = right > left && top > bottom ? new Rect(left, bottom, right - left, top - bottom) : default;
        Log.Info($"wrist menu page {page.name} is {own.width:0.##} x {own.height:0.##}, its contents {used.width:0.##} x {used.height:0.##} at {used.x:0.##}, {used.y:0.##}");
        if (own.width > 0 && own.height > 0 && own.width * own.height >= used.width * used.height * 0.5f) return own;
        return used.width > 0 ? used : throw new InvalidOperationException("the wrist menu's page has no size");
    }

    // Long texts get smaller.
    internal static void SetText(TMP_Text text, string value)
    {
        if (!text.enableAutoSizing)
        {
            text.fontSizeMax = text.fontSize;
            text.fontSizeMin = text.fontSize * 0.4f;
            text.enableAutoSizing = true;
            text.margin = new UnityEngine.Vector4 { x = 1.5f, z = 1.5f };   // the button's border
        }
        text.text = value;
    }
}

// A button or switch from WristMenu. Change it from any thread.
public abstract class WristItem
{
    string _label;
    bool _visible = true, _enabled = true, _shown = true;

    private protected WristItem(string label) => _label = label;

    // TextMeshPro rich text; see VendoText.Plain for text from elsewhere.
    public string Label { get => _label; set => Set(ref _label, value); }

    // Hidden ones take no room.
    public bool Visible { get => _visible; set => Set(ref _visible, value); }

    // A disabled one is faded and can't be pressed.
    public bool Enabled { get => _enabled; set => Set(ref _enabled, value); }

    // Asked again and again while the menu is open: the player sees this only while it says true.
    //   page.Number("Gravity", 0, 2, "gravity", 1).ShownWhen = () => low.Value;
    public Func<bool>? ShownWhen { get; set; }

    // The game's button, on Unity's thread. Null for a text, number or choice. Also null until the player opens the menu, and in a new scene until
    // they open it again.
    public ReactiveButton? Component => Ui.IsAlive(Placed) && Il2Cpp.ClassOf(Placed!.Target) == ReactiveButton.GameClass ? new ReactiveButton(Placed.Target) : null;

    internal GcHandle? Placed;
    GcHandle? _row;              // on a page, what the button is in
    internal ModIdentity? Mod;   // whose it is

    internal bool OpensPage;   // it stands with the settings, not under its mod's name

    private protected abstract void Press();
    internal void PressForTest() => Press();

    // On a page of its own: makes what the player sees, in a row there.
    internal virtual void Make(WristMenu.Parts parts)
    {
        GameUI.LayoutElement row = parts.Row(Label);
        Put(parts.Button(row.transform!, 0, parts.Width));
        _row = GcHandle.Weak(row);
        Refresh();
    }

    internal void AskShown()
    {
        Func<bool>? when = ShownWhen;
        bool show = when == null || Ask(ref when, true);
        if (when == null) ShownWhen = null;
        Set(ref _shown, show);
    }

    internal virtual void AskText() { }

    // A mod's function that fails is asked no more, and the rest of the menu goes on.
    private protected T Ask<T>(ref Func<T>? function, T otherwise)
    {
        try
        {
            return function!();
        }
        catch (Exception e)
        {
            Log.Error($"'{Label}' on the wrist menu", e);
            function = null;
            return otherwise;
        }
    }

    private protected virtual string Text => Label;

    private protected static void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        WristMenu.Changed();
    }

    internal virtual void TakeOut()
    {
        Placed?.Dispose();
        _row?.Dispose();
        Placed = _row = null;
    }

    internal void Put(ReactiveButton button)
    {
        TakeOut();
        Placed = GcHandle.Weak(button);
        button.OnClick!.AddListener(GameDelegate.UnityAction(button, () =>
        {
            if (Enabled) Press();
        }));
        List<TMP_Text> texts = Texts(button);
        foreach (TMP_Text other in texts.Skip(1)) other.gameObject!.SetActive(false);
        texts[0].gameObject!.SetActive(true);
        Refresh();
    }

    // What the player sees, as it is now.
    internal virtual void Refresh()
    {
        if (Component is not { } button) return;
        WristMenu.SetText(Texts(button)[0], Text);
        Fade(button);
        ShowOrHide(Ui.IsAlive(_row) ? new UnityEngine.Component(_row!.Target).gameObject! : button.gameObject!);
    }

    private protected void Fade(ReactiveButton button)
    {
        Texts(button)[0].alpha = Enabled ? 1 : 0.35f;
        if (button.GetComponent<GameUI.Selectable>() is { } s && s.interactable != Enabled) s.interactable = Enabled;
    }

    private protected void ShowOrHide(UnityEngine.GameObject go)
    {
        bool show = Visible && _shown;
        if (go.activeSelf != show) go.SetActive(show);
    }

    private protected static unsafe List<TMP_Text> Texts(ReactiveButton button)
    {
        nint array = button.gameObject!.GetComponentsInternal(TMP_Text.GameClass.TypeObject, true, true, true, false, 0);
        var list = new List<TMP_Text>();
        for (int i = 0; i < (int)Il2Cpp.ArrayLength(array); i++) list.Add(new TMP_Text(Il2Cpp.ArrayData<nint>(array)[i]));
        return list;
    }
}

public sealed class WristButton : WristItem
{
    readonly Action _onClick;

    internal WristButton(string label, Action onClick) : base(label) => _onClick = onClick;

    private protected override void Press() => _onClick();
}

public sealed class WristSwitch : WristItem
{
    readonly Action<bool>? _onChange;
    bool _value;

    internal WristSwitch(string label, bool value, Action<bool>? onChange) : base(label)
    {
        _value = value;
        _onChange = onChange;
    }

    // Setting it from code does not run onChange.
    public bool Value { get => _value; set => Set(ref _value, value); }

    private protected override string Text => $"{Label}: {(Value ? "<color=#7CFC7C>On</color>" : "Off")}";

    private protected override void Press()
    {
        Value = !Value;
        _onChange?.Invoke(Value);
    }
}
