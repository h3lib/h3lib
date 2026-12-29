using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using H3Lib.Unity;
using H3Game.TMPro;
using UnityEngine = H3Game.UnityEngine;

namespace H3Lib;

// Pages on the board right of the hub's stairs ("Most Recent Retrieval"). That is a picture on a screen, so page 1 is the
// game's own and the others are a panel in front of it: which mods there are, the pages of mods (ModPages) and the
// player's own (BoardPages). Two buttons beside the board turn them: touch one, or point at it and pull the trigger.
//
// Settings, in h3lib.cfg: "hub_board=off" leaves the board alone, "hub_board_debug=on" adds pages with numbers and errors.
//
// It isn't needed for anything, so when something goes wrong it takes itself away and says so once in the log. It does
// nothing outside the hub, and in the hub only looks twice a second whether the player is near.
static class HubBoard
{
    const string ScreenMaterial = "HubLatestUpdatesKiosk";
    const float Touch = 0.1f, Near = 5;

    static UnityEngine.GameObject? root, panel;
    static TextMeshPro title = null!, text = null!, count = null!;
    static float width, height;
    static List<ModPage> pages = [];
    static int page;   // 0 is the game's own
    static int seen;   // ModPages.Changes when we last looked
    static UnityEngine.GameObject? picture;
    static UnityEngine.Texture2D? pictureTexture;
    // The game's GC may take these and use their memory for something else, also while we still ask whether they are alive.
    static readonly List<GcHandle> kept = [], keptPicture = [];
    static readonly bool[] touching = new bool[2], pulled = new bool[2];
    static readonly HashSet<ModPage> broken = [];
    static GameTimer? looking;
    static GameListener? hands;   // only while the player is near
    static float nextTurn;

    static readonly Color dark = new(0.03f, 0.035f, 0.04f), blue = new(0.05f, 0.35f, 0.7f), light = new(0.85f, 0.87f, 0.9f);

    static Config Settings => Config.Shared(ModData.Combine("h3lib.cfg"));

    // So that players find the settings, also in a mod manager that shows .cfg files. One that is there stays as it is.
    public static void MakeSettings()
    {
        string path = ModData.Combine("h3lib.cfg");
        if (File.Exists(path)) return;
        File.WriteAllText(path, """
            # Settings of H3Lib. Remove this file to get the normal ones back.

            # The pages and the < and > buttons on the board right of the stairs in the hub: on or off.
            hub_board=on

            # Two more pages on that board, with numbers and errors, for people who make mods.
            hub_board_debug=off

            """.ReplaceLineEndings("\n"));
        Log.Info("made h3lib.cfg, with the normal settings");
    }

    public static void Start()
    {
        if (Settings.GetBool("hub_board_debug", false)) BoardPages.Debug();
        GameLoop.WhenSceneChanges(scene =>
        {
            TakeAway();
            if (scene.Name == "Hub" && Wanted()) GameLoop.After(1, () => Careful(Build));
        });
    }

    // Hub Board was a mod of its own; two of them would fight over the board.
    static bool Wanted() => Settings.GetBool("hub_board", true) && !File.Exists(ModData.Combine("Modloader/early_mods/libhubboard.so"));

    static void Careful(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Log.Own($"Hub Board is off until the hub loads again: {e.GetType().Name}: {e.Message}{e.StackTrace?.Split('\n')[0]}", warn: true);
            TakeAway();
        }
    }

    static void TakeAway()
    {
        looking?.Stop();
        hands?.Stop();
        (looking, hands) = (null, null);
        if (root.IsAlive()) UnityEngine.Object.Destroy(root);
        if (pictureTexture.IsAlive()) GameTexture.Free(pictureTexture);
        (root, panel, picture, pictureTexture) = (null, null, null, null);
        LetGo(kept);
        LetGo(keptPicture);
    }

    static T Keep<T>(T made, List<GcHandle> with) where T : Il2CppObject
    {
        with.Add(new GcHandle(made));
        return made;
    }

    static void LetGo(List<GcHandle> all)
    {
        foreach (GcHandle one in all) one.Dispose();
        all.Clear();
    }

    // --- making it ---------------------------------------------------------------------------------

    static void Build()
    {
        if (root.IsAlive()) return;
        UnityEngine.Renderer? screen = GameObjects.All<UnityEngine.Renderer>().FirstOrDefault(r => r.sharedMaterial?.name?.StartsWith(ScreenMaterial) == true);
        if (screen == null)
        {
            Log.Own($"Hub Board is off: no board with the material {ScreenMaterial} in the hub", warn: true);
            return;
        }
        UnityEngine.Transform at = screen.transform!;
        UnityEngine.Bounds box = screen.localBounds;
        Vector3 scale = at.lossyScale;

        // Its thin side points at the reader or away; the one that is most upright is up.
        (Vector3 Way, float Size)[] sides =
        [
            (at.right, box.m_Extents.x * 2 * MathF.Abs(scale.x)),
            (at.up, box.m_Extents.y * 2 * MathF.Abs(scale.y)),
            (at.forward, box.m_Extents.z * 2 * MathF.Abs(scale.z)),
        ];
        (Vector3 normal, _) = sides.MinBy(s => s.Size);
        (Vector3 up, height) = sides.Where(s => s.Way != normal).MaxBy(s => MathF.Abs(s.Way.y));
        width = sides.First(s => s.Way != normal && s.Way != up).Size;
        Vector3 center = at.TransformPoint(box.m_Center);
        if (Dot(normal, GamePlayer.Head!.position - center) < 0) normal = -normal;
        if (up.y < 0) up = -up;
        Log.Own($"Hub Board: board at {center}, {width:0.00} x {height:0.00} m, facing {normal}, up {up}; sides {string.Join(", ", sides.Select(s => s.Size.ToString("0.000")))}");

        root = Keep(Empty("Hub Board", null), kept);
        root.transform!.position = center + normal * 0.006f;
        root.transform.LookAt(center - normal, up);   // forward is away from the reader, as text wants it

        panel = Keep(Empty("Page", root.transform), kept);
        Flat(panel.transform!, width, height, dark, 0, 0, 0.002f);
        float edge = width * 0.05f;
        title = Keep(Text(panel.transform!, 0, height * 0.42f, width - edge * 2, height * 0.1f, width * 0.75f, TextAlignmentOptions.Left), kept);
        text = Keep(Text(panel.transform!, 0, -height * 0.05f, width - edge * 2, height * 0.8f, width * 0.45f, TextAlignmentOptions.TopLeft), kept);
        text.fontSizeMax = text.fontSize;
        text.fontSizeMin = text.fontSize * 0.4f;
        text.enableAutoSizing = true;
        text.overflowMode = TextOverflowModes.Truncate;

        for (int i = 0; i < 2; i++)
        {
            float z = wallZ[i] = Wall(i, normal);
            Flat(root.transform, 0.18f, 0.12f, blue, ButtonX(i), ButtonY, z);
            Text(root.transform, ButtonX(i), ButtonY, 0.18f, 0.09f, 0.6f, TextAlignmentOptions.Center, z).text = i == 0 ? "<" : ">";
        }
        Flat(root.transform, 0.18f, 0.07f, dark, ButtonX(1), ButtonY - 0.11f, wallZ[1]);
        count = Keep(Text(root.transform, ButtonX(1), ButtonY - 0.11f, 0.18f, 0.07f, 0.4f, TextAlignmentOptions.Center, wallZ[1]), kept);

        BoardPages.Changed();
        seen = ModPages.Changes;
        pages = BoardPages.All();
        Show(BoardPages.Start - 1);
        looking = GameLoop.Every(0.5f, () => Careful(Look));
    }

    // On the concrete left and right of the screen, 1.15 m above its lower edge, which is nearly on the floor.
    static float ButtonX(int button) => (button == 0 ? -1 : 1) * (width / 2 + 0.15f);
    static readonly float[] wallZ = new float[2];   // how far behind the page the concrete is, for each button

    static float Wall(int button, Vector3 normal)
    {
        Vector3 from = root!.transform!.TransformPoint(new Vector3(ButtonX(button), ButtonY, 0)) + normal * 0.5f;
        WorldHit? hit = GameWorld.Ray(from, -normal, 1.2f);
        Log.Own($"Hub Board: the wall behind button {button}: {hit?.Object.name}, {hit?.Distance - 0.5f:0.000} m behind the page");
        return hit is { } wall ? wall.Distance - 0.5f - 0.004f : 0;
    }

    static float ButtonY => -height / 2 + 1.15f;

    static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;

    static UnityEngine.GameObject Empty(string name, UnityEngine.Transform? parent)
    {
        var made = new UnityEngine.GameObject(UnityEngine.GameObject.GameClass.New());
        UnityEngine.GameObject.GameClass.Method(".ctor").CallVoid(made.Ptr);
        made.name = name;
        if (parent != null) made.transform!.SetParent(parent, false);
        return made;
    }

    static UnityEngine.GameObject Flat(UnityEngine.Transform parent, float w, float h, Color color, float x, float y, float z, UnityEngine.Texture2D? image = null)
    {
        var model = new GameModel("board");
        ModelPart part = model.AddPart(color, image);
        part.BothSides = true;
        part.AddQuad(new(-w / 2, -h / 2, 0), new(-w / 2, h / 2, 0), new(w / 2, h / 2, 0), new(w / 2, -h / 2, 0));
        UnityEngine.GameObject made = model.Place(default);
        made.transform!.SetParent(parent, false);
        made.transform.localPosition = new Vector3(x, y, z);
        return made;
    }

    static TextMeshPro Text(UnityEngine.Transform parent, float x, float y, float w, float h, float size, TextAlignmentOptions align, float z = 0)
    {
        TextMeshPro made = Empty("Text", parent).AddComponent<TextMeshPro>();
        if (GameObjects.All<TMP_Text>(true).Select(t => t.font).FirstOrDefault(f => f != null) is { } font) made.font = font;
        made.rectTransform!.sizeDelta = new Vector2(w, h);
        made.transform!.localPosition = new Vector3(x, y, z - 0.002f);
        made.fontSize = size;
        made.alignment = align;
        made.color = light;
        return made;
    }

    // --- pages -------------------------------------------------------------------------------------

    static void Show(int to)
    {
        int all = pages.Count + 1;
        page = (to % all + all) % all;
        nextTurn = UnityEngine.Time.realtimeSinceStartup + BoardPages.Turn;
        count.text = $"{page + 1} / {all}";
        panel!.SetActive(page > 0);
        if (picture.IsAlive()) UnityEngine.Object.Destroy(picture);
        if (pictureTexture != null) GameTexture.Free(pictureTexture);
        picture = null;
        pictureTexture = null;
        LetGo(keptPicture);
        if (page == 0) return;

        ModPage now = pages[page - 1];
        title.text = $"<b>{now.Title}</b>";
        text.text = TextOf(now);
        if (now.Picture == null) return;
        try
        {
            pictureTexture = Keep(GameTexture.Load(now.Picture), keptPicture);
            float shape = (float)pictureTexture.width / pictureTexture.height;   // as large as fits
            float w = MathF.Min(width, height * shape);
            picture = Keep(Flat(panel.transform!, w, w / shape, new Color(2, 2, 2), 0, 0, -0.003f, pictureTexture), keptPicture);
        }
        catch (Exception e)
        {
            if (broken.Add(now)) Log.Error($"the picture of the page {now.Title}, {now.Picture}", e);
            text.text = $"No picture: {VendoText.Plain(e.Message)}";
        }
    }

    // A mod's function can fail; that is told once, under the mod's name, and the page says so.
    static string TextOf(ModPage page)
    {
        try
        {
            return page.Live?.Invoke() ?? page.Text;
        }
        catch (Exception e)
        {
            if (broken.Add(page)) Log.Error($"the page {page.Title}", e);
            return "<color=#ff8800>This page has an error. The log says more.</color>";
        }
    }

    // Twice a second in the hub.
    static void Look()
    {
        if (!root.IsAlive())
        {
            TakeAway();
            return;
        }
        bool near = GamePlayer.Head is { } head && (head.position - root.transform!.position).magnitude < Near;
        if (near != (hands != null))
        {
            hands?.Stop();
            hands = near ? GameLoop.EveryFrame(() => Careful(Hands)) : null;
            for (int i = 0; i < 2; i++) (touching[i], pulled[i]) = (true, true);   // what they do already doesn't count
        }
        if (!near) return;

        bool changed = BoardPages.Changed();
        if (changed || seen != ModPages.Changes)
        {
            seen = ModPages.Changes;
            ModPage? now = page > 0 ? pages[page - 1] : null;
            pages = BoardPages.All();
            // Stay on it, also when others came before it or board.txt was read again.
            int at = now == null ? -1 : pages.IndexOf(now);
            if (at < 0 && now != null) at = pages.FindIndex(p => p.Title == now.Title);
            Show(at + 1);
        }
        else if (BoardPages.Turn > 0 && UnityEngine.Time.realtimeSinceStartup > nextTurn) Press(1);
        else if (page > 0 && pages[page - 1].Live != null) text.text = TextOf(pages[page - 1]);
    }

    static void Hands()
    {
        if (!root.IsAlive()) return;
        for (int button = 0; button < 2; button++)
        {
            Vector3 at = ButtonPlace(button);
            bool now = false;
            for (int hand = 0; hand < 2; hand++)
                now |= GamePlayer.Hand((ControllerHand)hand) is { } h && (h.position - at).magnitude < Touch;
            if (now && !touching[button]) Press(button);
            touching[button] = now;
        }
        for (int hand = 0; hand < 2; hand++)
        {
            bool now = Controls.IsHeld((ControllerHand)hand, ControllerButton.Trigger);
            if (now && !pulled[hand]) Point((ControllerHand)hand);
            pulled[hand] = now;
        }
    }

    static Vector3 ButtonPlace(int button) => root!.transform!.TransformPoint(new Vector3(ButtonX(button), ButtonY, wallZ[button]));

    static void Press(int button)
    {
        Show(page + (button == 0 ? -1 : 1));
        Log.Own($"Hub Board: page {page + 1} of {pages.Count + 1}, {(page == 0 ? "the game's own" : pages[page - 1].Title)}");
    }

    // Where that hand points on the board's plane.
    static void Point(ControllerHand hand)
    {
        if (!root.IsAlive() || GamePlayer.Hand(hand) is not { } from) return;
        Vector3 start = root.transform!.InverseTransformPoint(from.position), ahead = root.transform.InverseTransformPoint(from.position + from.forward) - start;
        if (start.z > 0 || ahead.z < 0.01f || -start.z / ahead.z > Near) return;
        Vector3 hit = start + ahead * (-start.z / ahead.z);
        for (int button = 0; button < 2; button++)
            if (MathF.Abs(hit.x - ButtonX(button)) < 0.1f && MathF.Abs(hit.y - ButtonY) < 0.08f) Press(button);
    }
}
