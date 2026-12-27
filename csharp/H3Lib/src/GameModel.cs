using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Linq;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using H3Lib.Unity;
using UnityEngine = H3Game.UnityEngine;

namespace H3Lib;

// Your own 3D models in the game.
//
//   static readonly GameModel crate = GameModel.BuiltIn("crate");   // models/crate.obj in the mod's folder
//   crate.PlaceInFront();                                           // or Place(position, rotation, solid: true)
//   crate.SpawnGrabbable(position);                                 // as an item, to pick up and throw
//   crate.Dress(gun);                                               // makes a gun look like a crate
//
//   GameModel ball = GameModel.Ball(0.1f, new Color(1, 0, 0));      // no file needed; also Box and Cylinder
//
// Files are Wavefront .obj, which every 3D program can export, with their .mtl and PNG, JPG or .ktx textures: map_Kd, and
// norm (or map_Bump), map_Pr and map_Pm for bumps, roughness and metal; see GameTexture. The build puts all of the mod's models folder into the mod; GameModel.Load reads one from disk instead. y is up
// and a model's front is where z points; 1 is a metre, see Fit.
//
// Loading and changing a model works on any thread, OnLoad included; showing it only on Unity's. Load each
// one once and place it as often as you like. What you place goes when the game changes scenes, the model
// stays until Dispose.
public sealed class GameModel : IDisposable
{
    const string ChildName = "H3Lib model";

    public string Name { get; }
    // One for each material. Change what you like, and call Refresh if the model is already in the scene.
    public List<ModelPart> Parts { get; } = new();

    UnityEngine.Mesh? mesh;
    readonly List<UnityEngine.Material> materials = new();
    readonly Dictionary<string, UnityEngine.Texture2D?> textures = new();
    readonly List<GcHandle> placed = new();
    GameModel? whole;   // see Take
    bool disposed;

    // Empty: fill it with AddPart.
    public GameModel(string name = "model") => Name = name;

    // --- making ------------------------------------------------------------------------------------

    // From the mod's models folder: BuiltIn("crate") is models/crate.obj. Throws if there is none.
    public static GameModel BuiltIn(string name)
    {
        string path = "models/" + name + (name.EndsWith(".obj", StringComparison.OrdinalIgnoreCase) ? "" : ".obj");
        Assembly mod = ModIdentity.Current.Assembly;
        byte[] file = ModelFiles.BuiltIn(path, mod) ?? throw ModelFiles.NotBuiltIn(name + ".obj", mod);
        return Read(Path.GetFileNameWithoutExtension(path), file, other => ModelFiles.BuiltInBeside(path, other, mod));
    }

    // An .obj file on disk, with its .mtl and textures beside it. Throws if it can't be read.
    public static GameModel Load(string path) =>
        Read(Path.GetFileNameWithoutExtension(path), File.ReadAllBytes(path), other => ModelFiles.Beside(path, other));

    static GameModel Read(string name, byte[] file, Func<string, byte[]?> open)
    {
        var model = new GameModel(name);
        try
        {
            model.Parts.AddRange(ObjFile.Read(file, open));
        }
        catch (InvalidDataException e)
        {
            throw new InvalidDataException($"model {name}, {e.Message}", e);
        }
        if (model.Parts.Count == 0) throw new InvalidDataException($"model {name} has no faces");
        return model;
    }

    // In metres, around its middle.
    public static GameModel Box(Vector3 size, Color color)
    {
        var model = new GameModel("box");
        model.AddPart(color).AddBox(Vector3.zero, size);
        return model;
    }

    public static GameModel Ball(float diameter, Color color)
    {
        var model = new GameModel("ball");
        model.AddPart(color).AddBall(Vector3.zero, diameter);
        return model;
    }

    public static GameModel Cylinder(float diameter, float height, Color color)
    {
        var model = new GameModel("cylinder");
        model.AddPart(color).AddCylinder(Vector3.zero, diameter, height);
        return model;
    }

    public ModelPart AddPart(Color color, UnityEngine.Texture2D? texture = null)
    {
        var part = new ModelPart(color, $"part {Parts.Count + 1}") { Texture = texture };
        Parts.Add(part);
        return part;
    }

    // Some of its parts as a model of their own, for something that moves by itself. The pictures stay with this one, which
    // must live as long.
    public GameModel Take(string name, IEnumerable<ModelPart> parts)
    {
        var model = new GameModel(name) { whole = this };
        model.Parts.AddRange(parts);
        return model;
    }

    // --- size --------------------------------------------------------------------------------------

    public Vector3 Size
    {
        get
        {
            (Vector3 min, Vector3 max) = Bounds();
            return max - min;
        }
    }

    // Makes the longest side this many metres and puts the middle at 0, 0, 0. For models in some other unit.
    public GameModel Fit(float longest)
    {
        (Vector3 min, Vector3 max) = Bounds();
        Vector3 size = max - min, middle = (min + max) / 2;
        float now = Longest(size);
        if (now <= 0) return this;
        foreach (ModelPart part in Parts)
            for (int i = 0; i < part.Points.Count; i++) part.Points[i] = (part.Points[i] - middle) * (longest / now);
        return this;
    }

    static float Longest(Vector3 size) => MathF.Max(size.x, MathF.Max(size.y, size.z));

    (Vector3 Min, Vector3 Max) Bounds()
    {
        Vector3 min = default, max = default;
        bool first = true;
        foreach (ModelPart part in Parts)
            foreach (Vector3 p in part.Points)
            {
                min = first ? p : new Vector3(MathF.Min(min.x, p.x), MathF.Min(min.y, p.y), MathF.Min(min.z, p.z));
                max = first ? p : new Vector3(MathF.Max(max.x, p.x), MathF.Max(max.y, p.y), MathF.Max(max.z, p.z));
                first = false;
            }
        return (min, max);
    }

    // --- showing -----------------------------------------------------------------------------------

    // solid: things and bullets hit it. It doesn't move by itself.
    public UnityEngine.GameObject Place(Vector3 position, bool solid = false) => Place(position, Quaternion.identity, solid);

    public UnityEngine.GameObject Place(Vector3 position, Quaternion rotation, bool solid = false)
    {
        UnityEngine.GameObject go = NewObject(Name);
        go.transform!.SetPositionAndRotation(position, rotation);
        if (solid) MakeSolid(go, moving: false);
        return go;
    }

    // At arm's length in front of the player's chest, facing them. Null while there is no player.
    public UnityEngine.GameObject? PlaceInFront(float distance = 0.5f, bool solid = false)
    {
        UnityEngine.Transform? head = Player.I?.Head;
        if (head == null) return null;
        Vector3 ahead = head.forward;
        // Looking straight up or down, the top of the head or the chin points ahead.
        if (ahead.x * ahead.x + ahead.z * ahead.z < 0.01f) ahead = ahead.y > 0 ? -head.up : head.up;
        float angle = MathF.Atan2(ahead.x, ahead.z);
        (float x, float z) = MathF.SinCos(angle);
        var facing = new Quaternion(0, MathF.Sin((angle + MathF.PI) / 2), 0, MathF.Cos((angle + MathF.PI) / 2));
        return Place(head.position + new Vector3(x, 0, z) * distance - Vector3.up * 0.3f, facing, solid);
    }

    // As one of the game's items, dressed up: the player can pick it up, throw it and put it away. It keeps
    // the item's weight and sound, and the game still takes it for that item. Without like, it is the
    // piece of junk that is nearest in size. Null if the game can't make the item. For a real item of your own, one the
    // game knows by its own name, use the mod Toppings.
    public UnityEngine.GameObject? SpawnGrabbable(Vector3 position, ItemDef? like = null)
    {
        Build();   // so that a mistake in the model doesn't leave the item behind
        ItemDef item = like ?? Junk(Longest(Size)) ?? throw new InvalidOperationException("the game has no junk items; give one as like");
        UnityEngine.GameObject? made = GameItems.Spawn(item, position);
        if (made == null) return null;
        Dress(made);
        return made;
    }

    static ItemDef? Junk(float size)
    {
        // Junk that is also something else does more than lie there.
        static bool Plain(ItemDef i) => !i.HasProperty<ItemFirearmDef>() && !i.HasProperty<ItemExplosiveDef>() && !i.HasProperty<ItemMultiObjectDef>()
            && !i.HasProperty<ItemLootContainerDef>() && !i.HasProperty<ItemWearableDef>() && !i.HasProperty<ItemPowerupDef>();
        float Off(ItemDef i) => MathF.Abs(Longest(i.Bounds.m_Extents * 2) - size);
        return GameItems.With<ItemJunkDef>().Where(Plain).MinBy(Off);
    }

    // Shows the model instead of what an item looks like, and gives it the model's shape to bump into
    // things unless solid is false. The hand holds it at inHand, a place on the model. Doing it again
    // changes the model.
    public void Dress(UnityEngine.GameObject item, Vector3 inHand = default, bool solid = true)
    {
        Build();
        UnityEngine.Transform root = item.transform!;
        if (root.Find(ChildName) is { } old)
        {
            old.SetParent(null, false);
            UnityEngine.Object.Destroy(old.gameObject);
        }

        // Not .enabled: the item's own scripts may switch that.
        foreach (UnityEngine.Renderer r in Below<UnityEngine.Renderer>(item)) r.forceRenderingOff = true;
        int layer = item.layer;
        bool first = true;
        foreach (UnityEngine.Collider c in Below<UnityEngine.Collider>(item))
        {
            if (c.isTrigger) continue;
            if (first) layer = c.gameObject!.layer;
            first = false;
            if (solid) c.enabled = false;
        }

        UnityEngine.GameObject go = NewObject(ChildName);
        go.layer = layer;
        UnityEngine.Transform t = go.transform!;
        t.SetParent(root, false);
        Vector3 scale = root.lossyScale;
        t.localScale = new Vector3(1 / NotZero(scale.x), 1 / NotZero(scale.y), 1 / NotZero(scale.z));

        Throwable? throwable = item.GetComponentInChildren<Throwable>(true);
        Interactable? interactable = item.GetComponentInChildren<Interactable>(true);
        GrabPoint? grip = throwable?.preferredGrabPoint ?? interactable?.grabPoints?.FirstOrDefault(g => g != null);
        Vector3 hand = grip == null ? Vector3.zero : root.InverseTransformPoint(grip.transform!.position);
        Vector3 own = t.localScale;
        t.localPosition = hand - new Vector3(inHand.x * own.x, inHand.y * own.y, inHand.z * own.z);

        if (!solid) return;
        MakeSolid(go, moving: true);
        if (throwable == null) return;
        try
        {
            // It keeps a list of its colliders for the sounds of hitting things.
            throwable._colliderImpactSoundIndex?.Clear();
            throwable.CacheOwnColliders();
        }
        catch (Il2CppException e)
        {
            Log.Warn($"model {Name}: the item may be silent when it hits things: {e.Message}");
        }
    }

    static float NotZero(float x) => x == 0 ? 1 : x;

    static List<T> Below<T>(UnityEngine.GameObject o) where T : UnityEngine.Component, IWrapper<T> =>
        GameArray<T?>.From(o.GetComponentsInternal(T.GameClass.TypeObject, true, true, true, false, 0), GameItem.Object(T.From))
            ?.Where(c => c != null).Select(c => c!).ToList() ?? [];

    void MakeSolid(UnityEngine.GameObject go, bool moving)
    {
        // Something that moves needs a shape without dents, and there is none for a flat model.
        Vector3 size = Size;
        const float Thin = 0.002f;
        if (moving && (size.x < Thin || size.y < Thin || size.z < Thin))
        {
            var box = go.AddComponent<UnityEngine.BoxCollider>();
            (Vector3 min, Vector3 max) = Bounds();
            box.center = (min + max) / 2;
            box.size = new Vector3(MathF.Max(size.x, Thin), MathF.Max(size.y, Thin), MathF.Max(size.z, Thin));
            return;
        }
        var shape = go.AddComponent<UnityEngine.MeshCollider>();
        shape.convex = moving;   // before the mesh, which is worked on when it is set
        shape.sharedMesh = mesh;
    }

    UnityEngine.GameObject NewObject(string name)
    {
        Build();
        Il2CppClass c = UnityEngine.GameObject.GameClass;
        var go = new UnityEngine.GameObject(c.New());
        var keep = new GcHandle(go);
        c.Method(".ctor", "System.String").Invoke(go, Il2Cpp.String(name));
        // Kept while it is in the scene, so what Place returned stays good for as long.
        ForgetGone();
        placed.Add(keep);
        go.AddComponent<UnityEngine.MeshFilter>().sharedMesh = mesh;
        SetMaterials(go.AddComponent<UnityEngine.MeshRenderer>());
        return go;
    }

    void ForgetGone()
    {
        foreach (GcHandle p in placed)
            if (!Ui.IsAlive(p)) p.Dispose();
        placed.RemoveAll(p => p.Target == 0);
    }

    // --- what Unity needs --------------------------------------------------------------------------

    // Shows changes in Parts, on everything of this model that is in the scene.
    public void Refresh()
    {
        if (mesh == null) return;   // not shown yet
        FillMesh();
        FillMaterials();
        ForgetGone();
        foreach (GcHandle p in placed)
        {
            var go = new UnityEngine.GameObject(p.Target);
            SetMaterials(go.GetComponent<UnityEngine.MeshRenderer>()!);
            if (go.GetComponent<UnityEngine.MeshCollider>() is { } shape) shape.sharedMesh = mesh;
        }
    }

    void Build()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!UnityAsset.IsAlive(mesh)) FillMesh();
        if (materials.Count != Parts.Count || !materials.All(GameMaterial.IsUsable)) FillMaterials();
    }

    void FillMesh()
    {
        foreach (ModelPart part in Parts) part.Complete();
        int count = Parts.Sum(p => p.Points.Count);
        if (Parts.Sum(p => p.Triangles.Count) == 0) throw new InvalidOperationException($"model {Name} has no triangles");

        if (UnityAsset.IsAlive(mesh)) mesh!.Clear();
        else
        {
            using var made = new GcHandle(UnityEngine.Mesh.GameClass.New());
            UnityEngine.Mesh.GameClass.Method(".ctor").Invoke(made.Target);
            mesh = new UnityEngine.Mesh(made.Target);
            UnityAsset.Keep(mesh, Name);
        }
        // Small numbers for the triangles only reach 65535 points.
        mesh.indexFormat = count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        Give(Parts.SelectMany(p => p.Points).ToArray(), "UnityEngine", "Vector3", a => mesh.vertices = a);
        Give(Parts.SelectMany(p => p.Normals).ToArray(), "UnityEngine", "Vector3", a => mesh.normals = a);
        Give(Parts.SelectMany(p => p.Uvs).ToArray(), "UnityEngine", "Vector2", a => mesh.uv = a);
        mesh.subMeshCount = Parts.Count;
        int first = 0;
        for (int i = 0; i < Parts.Count; i++)
        {
            int start = first, part = i;
            Give(Parts[i].Triangles.Select(t => t + start).ToArray(), "System", "Int32", a => mesh.SetTriangles(a, part, false));
            first += Parts[i].Points.Count;
        }
        mesh.RecalculateBounds();
        if (Parts.Any(p => p.HasNormalMap)) mesh.RecalculateTangents();   // which way a picture lies on it
    }

    static void Give<T>(T[] values, string ns, string type, Action<GameArray<T>?> to) where T : unmanaged
    {
        using var array = new GcHandle(UnityAsset.Array<T>(ns, type, values));
        to(GameArray<T>.From(array.Target, GameItem.Value<T>()));
    }

    void FillMaterials()
    {
        for (int i = 0; i < Parts.Count; i++)
        {
            ModelPart part = Parts[i];
            if (i == materials.Count) materials.Add(GameMaterial.New(part.Color));
            else if (!GameMaterial.IsUsable(materials[i]))
            {
                GameMaterial.Free(materials[i]);
                materials[i] = GameMaterial.New(part.Color);
            }
            materials[i].name = $"{Name} {part.Name}";
            GameMaterial.Set(materials[i], part.Color, part.Texture ?? FileTexture(part), part.Roughness, part.Metal, part.Glow, part.BothSides);
            GameMaterial.SetMaps(materials[i], part.NormalMap ?? FileNormal(part), part.RoughMetalMap ?? FileRoughMetal(part));
        }
        while (materials.Count > Parts.Count)
        {
            GameMaterial.Free(materials[^1]);
            materials.RemoveAt(materials.Count - 1);
        }
    }

    UnityEngine.Texture2D? FileTexture(ModelPart part)
    {
        if (part.TextureName == null || part.TextureFile == null) return null;
        return Once(part.TextureName, () => GameTexture.FromBytes(part.TextureFile, true, part.TextureName));
    }

    UnityEngine.Texture2D? FileNormal(ModelPart part) =>
        part.NormalFile is { } n ? Once("normal " + n.Name, () => GameTexture.FromBytes(n.File, TextureKind.Normal, n.Name)) : null;

    // One picture for both, as glTF has them, or one each; grey will do for those.
    UnityEngine.Texture2D? FileRoughMetal(ModelPart part)
    {
        if (part.RoughFile == null && part.MetalFile == null) return null;
        (string roughName, byte[] roughFile) = part.RoughFile ?? ("", []);
        (string metalName, byte[] metalFile) = part.MetalFile ?? ("", []);
        return Once($"rough {roughName} metal {metalName}", () =>
        {
            if (roughName == metalName) return GameTexture.FromBytes(roughFile, TextureKind.RoughMetal, roughName);
            if (GameTexture.IsKtx(roughFile) || GameTexture.IsKtx(metalFile)) throw new InvalidDataException("a .ktx must be the same one for map_Pr and map_Pm");
            (int Width, int Height, Color32[] Pixels)? rough = roughName == "" ? null : GameTexture.Pixels(roughFile, roughName), metal = metalName == "" ? null : GameTexture.Pixels(metalFile, metalName);
            (int width, int height, Color32[] pixels) = rough ?? metal!.Value;
            if (rough != null && metal != null && metal.Value.Pixels.Length != pixels.Length) throw new InvalidDataException($"{roughName} and {metalName} must be the same size");
            var both = new Color32[pixels.Length];
            for (int i = 0; i < both.Length; i++) both[i] = new Color32 { r = 255, g = rough?.Pixels[i].g ?? 255, b = metal?.Pixels[i].b ?? 255, a = 255 };
            return GameTexture.Numbers(width, height, both, roughName + metalName);
        });
    }

    UnityEngine.Texture2D? Once(string key, Func<UnityEngine.Texture2D> make)
    {
        if (whole != null) return whole.Once(key, make);
        if (textures.TryGetValue(key, out UnityEngine.Texture2D? texture)) return texture;
        try
        {
            texture = make();
        }
        catch (Exception e) when (e is InvalidDataException or Il2CppException)
        {
            Log.Warn($"model {Name}: {e.Message}");
        }
        return textures[key] = texture;
    }

    void SetMaterials(UnityEngine.Renderer renderer)
    {
        using var array = new GcHandle(GameArray.Of(UnityEngine.Material.GameClass, UnityEngine.Material.From, materials));
        renderer.sharedMaterials = GameArray<UnityEngine.Material?>.From(array.Target, GameItem.Object(UnityEngine.Material.From));
    }

    // Frees the memory, and takes away everything that shows this model. Items it was put on become
    // invisible, so remove those yourself.
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (GcHandle p in placed)
        {
            if (Ui.IsAlive(p)) UnityEngine.Object.Destroy(new UnityEngine.GameObject(p.Target));
            p.Dispose();
        }
        placed.Clear();
        UnityAsset.Destroy(mesh);
        foreach (UnityEngine.Material m in materials) GameMaterial.Free(m);
        foreach (UnityEngine.Texture2D? t in textures.Values)
            if (t is not null) GameTexture.Free(t);
        mesh = null;
        materials.Clear();
        textures.Clear();
    }
}
