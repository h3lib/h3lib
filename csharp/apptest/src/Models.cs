using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// GameModel, GameMaterial and GameTexture: a house a metre behind the player, a grabbable one in the left
// hand, one from disk, and a mesh with more points than 16 bits can count.
static class Models
{
    // The house, solid, its front away from the player. Stays for a photograph; Remove takes it away. On a
    // good one each F reads the right way round, with red at its top left and blue at its bottom right.
    public static UnityEngine.GameObject? Shown;
    static GameModel? house;

    public static void Remove()
    {
        house?.Dispose();
        house = null;
        Shown = null;
    }

    static float Apart(Vector3 a, Vector3 b) => (a - b).magnitude;
    static string M(Vector3 v) => $"({v.x:0.000}, {v.y:0.000}, {v.z:0.000})";

    public static void Run(Action<string, bool> check)
    {
        ListShaders();
        FromDisk(check);

        house = GameModel.BuiltIn("house").Fit(0.5f);
        check($"parts: {string.Join(", ", house.Parts.Select(p => $"{p.Name} {p.Triangles.Count / 3}"))}; {M(house.Size)}",
            house.Parts.Select(p => p.Triangles.Count / 3).SequenceEqual([8, 8, 4]) && MathF.Abs(house.Size.x - 0.5f) < 0.001f);

        UnityEngine.Transform head = Player.I!.Head!;
        float angle = MathF.Atan2(-head.forward.x, -head.forward.z);   // away from what the player looks at
        Vector3 at = head.position + new Vector3(MathF.Sin(angle), -0.3f, MathF.Cos(angle));
        UnityEngine.GameObject shown = Shown = house.Place(at, new Quaternion(0, MathF.Sin(angle / 2), 0, MathF.Cos(angle / 2)), solid: true);
        var r = shown.GetComponent<UnityEngine.MeshRenderer>()!;
        UnityEngine.Bounds box = r.bounds;
        Log.Info($"the house is at {M(shown.transform!.position)}, facing {M(shown.transform.forward)}; bounds {M(box.m_Center)} half {M(box.m_Extents)}");
        check($"bounds where it was put, {Apart(box.m_Center, at):0.000} m off", Apart(box.m_Center, at) < 0.02f && box.m_Extents.y > 0.15f && box.m_Extents.y < 0.25f);

        using (var keep = new GcHandle(r.sharedMaterials))
        {
            foreach (UnityEngine.Material? m in r.sharedMaterials!)
                Log.Info($"material {m!.name}: {m.shader?.name}, works here {m.shader?.isSupported}, queue {m.renderQueue}, keywords {string.Join(" ", m.shaderKeywords ?? Enumerable.Empty<string?>())}");
            UnityEngine.Material wall = r.sharedMaterials[0]!, roof = r.sharedMaterials[1]!;
            UnityEngine.Texture? picture = wall.GetTexture(UnityEngine.Shader.PropertyToID("_BaseMap"));
            check($"the wall's picture: {picture?.name}, {picture?.width} x {picture?.height}", picture is { width: 64, height: 64 });
            Color red = roof.GetColor("_BaseColor");
            check($"the roof's colour: {red.r:0.00} {red.g:0.00} {red.b:0.00}", MathF.Abs(red.r - 0.75f) < 0.01f && MathF.Abs(red.g - 0.1f) < 0.01f);
            check($"shader: {wall.shader!.name}", wall.shader.name == "Shader Graphs/Footlong Standard");
        }

        house.Parts[2].Color = new Color(0.1f, 0.6f, 0.2f);
        house.Refresh();
        Color green = r.sharedMaterials![2]!.GetColor("_BaseColor");
        check($"recoloured: {green.g:0.00}", MathF.Abs(green.g - 0.6f) < 0.01f);

        Shapes(check, at);
        Many(check, at);
        Grabbable(check);

        GameLoop.After(0.5f, () =>
        {
            Log.Info($"the house is seen by a camera: {r.isVisible}");
            UnityEngine.RaycastHit hit = default;
            bool any = UnityEngine.Physics.Raycast(at + Vector3.up, -Vector3.up, ref hit, 1.5f);
            check($"solid: a ray from above hits {hit.collider?.name} at {M(hit.point)}", any && hit.collider!.gameObject == shown);
            hit = default;
            if (UnityEngine.Physics.Raycast(head.position, -Vector3.up, ref hit, 3))
                Log.Info($"below the player's head: {hit.collider?.name}, layer {hit.collider?.gameObject?.layer}; the house has layer {shown.layer}");
        });
    }

    // What the game itself uses, to know what to borrow from.
    static void ListShaders()
    {
        var count = new Dictionary<string, int>();
        foreach (UnityEngine.MeshRenderer r in GameObjects.All<UnityEngine.MeshRenderer>())
        {
            string name = r.sharedMaterial?.shader?.name ?? "none";
            count[name] = count.GetValueOrDefault(name) + 1;
        }
        Log.Info($"shaders in the scene: {string.Join(", ", count.OrderByDescending(c => c.Value).Select(c => $"{c.Key} {c.Value}"))}");
        Log.Info($"Shader.Find: Footlong Standard {UnityEngine.Shader.Find("Shader Graphs/Footlong Standard") != null}, URP Lit {UnityEngine.Shader.Find("Universal Render Pipeline/Lit") != null}");
    }

    static void FromDisk(Action<string, bool> check)
    {
        string dir = ModData.Combine("apptest-model");
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(dir + "/tile.obj", "mtllib My Colours.mtl\nv 0 0 0\nv 1 0 0\nv 1 1 0\nv 0 1 0\nusemtl gold\nf -4 -3 -2 -1\n");
            File.WriteAllText(dir + "/my colours.mtl", "newmtl gold\nKd 1 0.8 0.2\nPm 1\nPr 0.25\n");
            using GameModel tile = GameModel.Load(Path.GetFullPath(dir + "/tile.obj"));
            ModelPart gold = tile.Parts.Single();
            check($"from disk: {gold.Name}, {gold.Triangles.Count / 3} triangles, metal {gold.Metal}, roughness {gold.Roughness}, x to {gold.Points.Min(p => p.x)}",
                gold is { Name: "gold", Metal: 1, Roughness: 0.25f } && gold.Triangles.Count == 6 && gold.Points.Min(p => p.x) == -1);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
        try
        {
            GameModel.BuiltIn("nothing");
            check("a model that isn't there", false);
        }
        catch (FileNotFoundException e)
        {
            check($"a model that isn't there: {e.Message}", e.Message.Contains("house.obj"));
        }
    }

    static void Shapes(Action<string, bool> check, Vector3 near)
    {
        var red = new Color(1, 0, 0);
        foreach (GameModel model in (GameModel[])[GameModel.Box(new Vector3(0.1f, 0.2f, 0.3f), red), GameModel.Ball(0.2f, red), GameModel.Cylinder(0.1f, 0.3f, red)])
        {
            UnityEngine.GameObject go = model.Place(near + Vector3.up);
            Vector3 half = go.GetComponent<UnityEngine.MeshRenderer>()!.bounds.m_Extents;
            check($"{model.Name}: {M(half * 2)}, asked {M(model.Size)}", Apart(half * 2, model.Size) < 0.01f);
            model.Dispose();
        }
    }

    static void Many(Action<string, bool> check, Vector3 near)
    {
        const int Side = 270;   // 72900 points
        var sheet = new GameModel("sheet");
        ModelPart part = sheet.AddPart(new Color(1, 1, 1));
        for (int y = 0; y < Side; y++)
            for (int x = 0; x < Side; x++) part.Points.Add(new Vector3(x * 0.001f, y * 0.001f, 0));
        for (int y = 0; y < Side - 1; y++)
            for (int x = 0; x < Side - 1; x++)
            {
                int i = y * Side + x;
                part.Triangles.AddRange([i, i + Side, i + Side + 1, i, i + Side + 1, i + 1]);
            }
        long start = Environment.TickCount64;
        UnityEngine.GameObject go = sheet.Place(near + Vector3.up);
        UnityEngine.Mesh mesh = go.GetComponent<UnityEngine.MeshFilter>()!.sharedMesh!;
        GcHandle.KeepForever(mesh);
        GcHandle.KeepForever(go);
        check($"a big mesh: {mesh.vertexCount} points, {mesh.indexFormat}, made in {Environment.TickCount64 - start} ms",
            mesh.vertexCount == Side * Side && mesh.indexFormat == UnityEngine.Rendering.IndexFormat.UInt32);
        sheet.Dispose();
        GameLoop.After(0.2f, () => check("Dispose removes the object and frees the mesh",
            !UnityEngine.Object.IsNativeObjectAlive(go) && !UnityEngine.Object.IsNativeObjectAlive(mesh)));
    }

    static void Grabbable(Action<string, bool> check)
    {
        Log.Info($"junk: {string.Join(", ", GameItems.With<ItemJunkDef>().Take(40).Select(i => $"{i.name} {M(i.Bounds.m_Extents * 2)} {i.MassGrams:0} g"))}");
        GameModel toy = GameModel.BuiltIn("house").Fit(0.12f);
        UnityEngine.Transform head = Player.I!.Head!;
        UnityEngine.GameObject? made = toy.SpawnGrabbable(head.position + new Vector3(0, 0.3f, 0));
        check($"as an item: {(made == null ? "nothing" : GameItems.Of(made)?.name)}", made != null);
        if (made == null) return;
        GcHandle.KeepForever(made);
        foreach (UnityEngine.Component c in Components(made))
            Log.Info($"  | {c.gameObject!.name}: {c.Class.Name}, layer {c.gameObject.layer}");

        UnityEngine.Transform model = made.transform!.Find("H3Lib model")!;
        var shape = model.GetComponent<UnityEngine.MeshCollider>()!;
        check($"dressed: collider {shape.enabled}, convex {shape.convex}, on layer {model.gameObject!.layer}; the item's own look is hidden",
            shape.enabled && shape.convex && Components(made).Where(c => c.gameObject != model.gameObject).All(c => Is(c, UnityEngine.Renderer.GameClass) is false || new UnityEngine.Renderer(c.Ptr).forceRenderingOff));

        Interactable? thing = made.GetComponentInChildren<Interactable>();
        Rigidbody(made, "before");
        check($"can be held: grab points {thing?.grabPoints?.Count}", thing?.grabPoints?.Count > 0);
        if (thing == null) { Clean(); return; }
        InteractionHand hand = Player.I.LeftInteractionHand!;
        GcHandle.KeepForever(hand);
        // The other tests use the hands in this frame.
        GameLoop.After(1, () =>
        {
            made.GetComponentInChildren<Interactable>()?.Let(i => hand.ForceGrab(i, null, InteractionHand_GrabInput.Grip));
            check($"in the left hand: {GameItems.Held(ControllerHand.Left)?.name}", GameItems.Held(ControllerHand.Left) != null);
            GameLoop.After(1.5f, () =>
            {
                Vector3 now = made.GetComponentInChildren<UnityEngine.MeshCollider>()!.bounds.m_Center;
                float away = Apart(now, hand.transform!.position);
                Rigidbody(made, "held");
                Log.Info($"NOT TESTED, as nobody grips it: held {GameItems.Held(ControllerHand.Left) != null}, {away:0.00} m from the hand");
                hand.ForceDrop();
                Clean();
            });
        });

        void Clean()
        {
            UnityEngine.Object.Destroy(made);
            toy.Dispose();
        }
    }

    static void Rigidbody(UnityEngine.GameObject o, string when)
    {
        UnityEngine.Rigidbody? body = o.GetComponentInChildren<UnityEngine.Rigidbody>();
        Log.Info($"{when}: {(body == null ? "no rigidbody" : $"mass {body.mass:0.000} kg, its middle at {M(body.centerOfMass)}, moving {body.linearVelocity.magnitude:0.00} m/s")}");
    }

    static void Let<T>(this T it, Action<T> action) => action(it);

    static bool Is(Il2CppObject o, Il2CppClass wanted)
    {
        Il2CppClass c = o.Class;
        while (!c.IsNull && c != wanted) c = c.Parent;
        return !c.IsNull;
    }

    static List<UnityEngine.Component> Components(UnityEngine.GameObject o) =>
        GameArray<UnityEngine.Component?>.From(o.GetComponentsInternal(UnityEngine.Component.GameClass.TypeObject, true, true, true, false, 0), GameItem.Object(UnityEngine.Component.From))!
            .Where(c => c != null).Select(c => c!).ToList();
}
