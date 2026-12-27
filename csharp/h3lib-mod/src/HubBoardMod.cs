using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.TMPro;
using UnityEngine = H3Game.UnityEngine;

namespace HubBoard;

// Debug tool: pages for the board right of the hub's stairs ("Most Recent Retrieval"). That is a picture on a screen, so
// page 1 is the game's own and the others are a panel in front of it. Two buttons beside the board turn the pages: touch
// one, or point at it and pull the trigger.
//
// Your pages, and the settings, are in <ModData>/board.txt; see Pages.cs. h3lib.cfg "hub_board=off" leaves the board alone.
sealed class HubBoardMod : Mod
{
    const string ScreenMaterial = "HubLatestUpdatesKiosk";
    const float Touch = 0.1f, PointWithin = 5;

    static UnityEngine.GameObject? root, panel;
    static TextMeshPro title = null!, text = null!, count = null!;
    static float width, height;
    static List<Page> pages = [];
    static int page;   // 0 is the game's own
    static UnityEngine.GameObject? picture;
    static UnityEngine.Texture2D? pictureTexture;
    static readonly bool[] touching = new bool[2];
    static float nextLook, nextTurn;

    static readonly Color dark = new(0.03f, 0.035f, 0.04f), blue = new(0.05f, 0.35f, 0.7f), light = new(0.85f, 0.87f, 0.9f);

    protected override void OnLoad()
    {
        Pages.Listen();
        GameLoop.WhenSceneChanges(scene =>
        {
            root = null;   // gone with the scene
            if (scene.Name == "Hub") GameLoop.After(1, Build);
        });
        GameLoop.EveryFrame(Frame);
        foreach (ControllerHand hand in Enum.GetValues<ControllerHand>())
            Controls.WhenPressed(hand, ControllerButton.Trigger, () => Point(hand));
    }

    // --- making it ---------------------------------------------------------------------------------

    static void Build()
    {
        if (root.IsAlive()) return;
        UnityEngine.Renderer? screen = GameObjects.All<UnityEngine.Renderer>().FirstOrDefault(r => r.sharedMaterial?.name?.StartsWith(ScreenMaterial) == true);
        if (screen == null)
        {
            Log.Warn($"no board with the material {ScreenMaterial} in the hub");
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
        Log.Info($"board at {center}, {width:0.00} x {height:0.00} m, facing {normal}, up {up}; sides {string.Join(", ", sides.Select(s => s.Size.ToString("0.000")))}");

        root = Empty("Hub Board", null);
        root.transform!.position = center + normal * 0.006f;
        root.transform.LookAt(center - normal, up);   // forward is away from the reader, as text wants it

        panel = Empty("Page", root.transform);
        Flat(panel.transform!, width, height, dark, 0, 0, 0.002f);
        float edge = width * 0.05f;
        title = Text(panel.transform!, 0, height * 0.42f, width - edge * 2, height * 0.1f, width * 0.75f, TextAlignmentOptions.Left);
        text = Text(panel.transform!, 0, -height * 0.05f, width - edge * 2, height * 0.8f, width * 0.45f, TextAlignmentOptions.TopLeft);

        for (int i = 0; i < 2; i++)
        {
            float z = wallZ[i] = Wall(i, normal);
            Flat(root.transform, 0.18f, 0.12f, blue, ButtonX(i), ButtonY, z);
            Text(root.transform, ButtonX(i), ButtonY, 0.18f, 0.09f, 0.6f, TextAlignmentOptions.Center, z).text = i == 0 ? "<" : ">";
        }
        Flat(root.transform, 0.18f, 0.07f, dark, ButtonX(1), ButtonY - 0.11f, wallZ[1]);
        count = Text(root.transform, ButtonX(1), ButtonY - 0.11f, 0.18f, 0.07f, 0.4f, TextAlignmentOptions.Center, wallZ[1]);

        Pages.Changed();
        pages = Pages.All();
        Show(Pages.Start - 1);
    }

    // On the concrete left and right of the screen, 1.15 m above its lower edge, which is nearly on the floor.
    static float ButtonX(int button) => (button == 0 ? -1 : 1) * (width / 2 + 0.15f);
    static readonly float[] wallZ = new float[2];   // how far behind the page the concrete is, for each button

    static float Wall(int button, Vector3 normal)
    {
        Vector3 from = root!.transform!.TransformPoint(new Vector3(ButtonX(button), ButtonY, 0)) + normal * 0.5f;
        WorldHit? hit = GameWorld.Ray(from, -normal, 1.2f);
        Log.Info($"the wall behind button {button}: {hit?.Object.name}, {hit?.Distance - 0.5f:0.000} m behind the page");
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
        nextTurn = UnityEngine.Time.realtimeSinceStartup + Pages.Turn;
        count.text = $"{page + 1} / {all}";
        panel!.SetActive(page > 0);
        if (picture.IsAlive()) UnityEngine.Object.Destroy(picture);
        if (pictureTexture != null) GameTexture.Free(pictureTexture);
        picture = null;
        pictureTexture = null;
        if (page == 0) return;

        Page now = pages[page - 1];
        title.text = $"<b>{now.Title}</b>";
        text.text = now.Live?.Invoke() ?? now.Text;
        if (now.Picture == null) return;
        try
        {
            pictureTexture = GameTexture.Load(now.Picture);
            float shape = (float)pictureTexture.width / pictureTexture.height;   // as large as fits
            float w = MathF.Min(width, height * shape);
            picture = Flat(panel.transform!, w, w / shape, new Color(2, 2, 2), 0, 0, -0.003f, pictureTexture);
        }
        catch (Exception e)
        {
            Log.Error($"picture {now.Picture}", e);
            text.text = $"No picture: {VendoText.Plain(e.Message)}";
        }
    }

    static void Frame()
    {
        Pages.Frame();
        if (!root.IsAlive()) return;
        for (int button = 0; button < 2; button++)
        {
            Vector3 at = ButtonPlace(button);
            bool now = Enum.GetValues<ControllerHand>().Any(hand => GamePlayer.Hand(hand) is { } h && (h.position - at).magnitude < Touch);
            if (now && !touching[button]) Press(button);
            touching[button] = now;
        }

        float time = UnityEngine.Time.realtimeSinceStartup;
        if (time < nextLook) return;
        nextLook = time + 0.5f;
        if (Pages.Changed())
        {
            pages = Pages.All();
            Show(page);
        }
        else if (Pages.Turn > 0 && time > nextTurn) Press(1);
        else if (page > 0 && pages[page - 1].Live is { } live) text.text = live();
    }

    static Vector3 ButtonPlace(int button) => root!.transform!.TransformPoint(new Vector3(ButtonX(button), ButtonY, wallZ[button]));

    static void Press(int button)
    {
        Show(page + (button == 0 ? -1 : 1));
        Log.Info($"page {page + 1} of {pages.Count + 1}: {(page == 0 ? "the game's own" : pages[page - 1].Title)}");
    }

    // Where that hand points on the board's plane.
    static void Point(ControllerHand hand)
    {
        if (!root.IsAlive() || GamePlayer.Hand(hand) is not { } from) return;
        Vector3 start = root.transform!.InverseTransformPoint(from.position), ahead = root.transform.InverseTransformPoint(from.position + from.forward) - start;
        if (start.z > 0 || ahead.z < 0.01f || -start.z / ahead.z > PointWithin) return;
        Vector3 hit = start + ahead * (-start.z / ahead.z);
        for (int button = 0; button < 2; button++)
            if (MathF.Abs(hit.x - ButtonX(button)) < 0.1f && MathF.Abs(hit.y - ButtonY) < 0.08f) Press(button);
    }
}
