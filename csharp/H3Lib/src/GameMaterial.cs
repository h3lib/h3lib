using System.Collections.Generic;
using System.Linq;
using H3Lib.Unity;
using UnityEngine = H3Game.UnityEngine;

namespace H3Lib;

// Materials that look right in this game, in your colour or with your picture on them.
//
//   renderer.material = GameMaterial.New(new Color(1, 0.8f, 0.2f), roughness: 0.3f, metal: 1);   // gold
//
// They are copies of one that the game uses for its own things. They stay until GameMaterial.Free, so make
// one of each and use it again. On Unity's thread only.
public static class GameMaterial
{
    // What nearly everything in the game is made of.
    const string Standard = "Shader Graphs/Footlong Standard";

    // roughness: 0 is like a mirror, 1 is matt. metal: 0 or 1. The texture is multiplied by the colour.
    public static UnityEngine.Material New(Color color, UnityEngine.Texture2D? texture = null, float roughness = 0.8f, float metal = 0)
    {
        UnityEngine.Material material = Copy(Plain(), "H3Lib material");
        Set(material, color, texture, roughness, metal);
        return material;
    }

    // Changes one that New made. glow: the colour it gives off by itself, black for none.
    public static void Set(UnityEngine.Material material, Color color, UnityEngine.Texture2D? texture = null,
        float roughness = 0.8f, float metal = 0, Color glow = default, bool bothSides = false)
    {
        foreach (string name in (string[])["_BaseColor", "_Color"])
            if (material.HasProperty(name)) material.SetColor(name, color);
        foreach (string name in (string[])["_BaseMap", "_MainTex"])
            if (material.HasProperty(name)) material.SetTexture(name, texture);
        if (material.HasProperty("_OccRoughMetal"))
            material.SetVector("_OccRoughMetal", new UnityEngine.Vector4 { x = 1, y = roughness, z = metal, w = 1 });
        SetFloat(material, "_Smoothness", 1 - roughness);
        SetFloat(material, "_Metallic", metal);
        SetFloat(material, "_Cull", bothSides ? 0 : 2);

        bool glows = glow.r > 0 || glow.g > 0 || glow.b > 0;
        if (material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor", new Color(glow.r, glow.g, glow.b));
        SetFloat(material, "_EmissionIntensity", glows ? 1 : 0);
        SetFloat(material, "_EMISSION", glows ? 1 : 0);
        if (glows) material.EnableKeyword("_EMISSION");
        else material.DisableKeyword("_EMISSION");
    }

    // Bumps, and how rough and metal it is from place to place; null for neither. From GameTexture with TextureKind.Normal and
    // RoughMetal. Call it after Set, whose roughness and metal are multiplied by what is in the picture: give 1 and 1.
    // The mesh needs tangents for the bumps, which GameModel makes.
    public static void SetMaps(UnityEngine.Material material, UnityEngine.Texture2D? normal, UnityEngine.Texture2D? roughMetal)
    {
        if (!material.HasProperty("_PbrMap") || !material.HasProperty("_BumpMap")) return;
        bool on = normal is not null || roughMetal is not null, had = material.IsKeywordEnabled("_NORMALMAP") && material.IsKeywordEnabled("_BASEALPHAMODE_PBRMAP");
        if (!on && !had) return;
        if (!UnityAsset.IsAlive(flat)) flat = GameTexture.Numbers(4, 4, Enumerable.Repeat(new Color32 { r = 128, g = 128, b = 128, a = 128 }, 16).ToArray(), "H3Lib flat");
        if (!UnityAsset.IsAlive(white)) white = GameTexture.Numbers(4, 4, Enumerable.Repeat(new Color32 { r = 255, g = 255, b = 255, a = 255 }, 16).ToArray(), "H3Lib white");
        material.SetTexture("_BumpMap", normal ?? flat);
        material.SetTexture("_PbrMap", roughMetal ?? white);
        // The game's build has these two together, with and without glow, and few other sets of switches.
        foreach (string? name in material.shaderKeywords?.ToArray() ?? [])
            if (name != null && name != "_EMISSION") material.DisableKeyword(name);
        material.EnableKeyword("_BASEALPHAMODE_PBRMAP");
        material.EnableKeyword("_NORMALMAP");
        SetFloat(material, "_BASEALPHAMODE", 2);
        SetFloat(material, "_BumpScale", 1);
    }

    static UnityEngine.Texture2D? flat, white;

    public static void Free(UnityEngine.Material material) => UnityAsset.Destroy(material);

    // Whether it can still be drawn. The game may have unloaded what we borrowed it from.
    internal static bool IsUsable(UnityEngine.Material? material) =>
        UnityAsset.IsAlive(material) && material!.shader is { } s && UnityEngine.Object.IsNativeObjectAlive(s) && s.name == shader;

    static void SetFloat(UnityEngine.Material material, string name, float value)
    {
        if (material.HasProperty(name)) material.SetFloat(name, value);
    }

    // --- what to copy ------------------------------------------------------------------------------

    static UnityEngine.Material? plain;
    static string? shader;

    // Our own copy of a material that is in use in the scene, without its pictures. In use, because the
    // game's build only has the shader variants (sets of keywords) that its own materials need, and one
    // that is there draws right. The one with the fewest keywords has the fewest extras.
    static UnityEngine.Material Plain()
    {
        if (IsUsable(plain)) return plain!;
        UnityAsset.Destroy(plain);
        plain = null;

        using var best = new Borrowed();
        var seen = new HashSet<int>();
        using (var renderers = new GcHandle(UnityEngine.Object.FindObjectsOfType(UnityEngine.MeshRenderer.GameClass.TypeObject, false)))
            foreach (UnityEngine.Renderer? r in GameArray<UnityEngine.Renderer?>.From(renderers.Target, GameItem.Object(UnityEngine.Renderer.From)) ?? Enumerable.Empty<UnityEngine.Renderer?>())
            {
                using var materials = new GcHandle(r!.sharedMaterials);
                foreach (UnityEngine.Material? m in GameArray<UnityEngine.Material?>.From(materials.Target, GameItem.Object(UnityEngine.Material.From)) ?? Enumerable.Empty<UnityEngine.Material?>())
                    if (m != null && UnityEngine.Object.IsNativeObjectAlive(m) && seen.Add(m.GetInstanceID())) best.Offer(m);
            }

        string from;
        if (best.Material is { } found)
        {
            from = $"{found.name}, {best.Keywords} keywords";
            plain = Copy(found, "H3Lib plain");
        }
        else
        {
            UnityEngine.Shader s = UnityEngine.Shader.Find(Standard) ?? throw new System.InvalidOperationException("the scene has no material to copy");
            from = "nothing in the scene";
            plain = Create("UnityEngine.Shader", s, "H3Lib plain");
        }
        shader = plain.shader!.name;
        foreach (string name in (string[])["_BumpMap", "_PbrMap", "_EmissionMap", "_DetailMap", "_DecalMap", "_RGBTintMap", "_MetallicGlossMap", "_OcclusionMap"])
            if (plain.HasProperty(name)) plain.SetTexture(name, null);
        SetFloat(plain, "_VertexColorStrength", 0);
        SetFloat(plain, "_SimpleShade", 0);
        SetFloat(plain, "_Cutoff", 0);
        Set(plain, new Color(1, 1, 1));
        Log.Info($"materials: {shader}, like {from}");
        return plain;
    }

    static UnityEngine.Material Copy(UnityEngine.Material source, string name) => Create("UnityEngine.Material", source, name);

    static UnityEngine.Material Create(string type, nint from, string name)
    {
        Il2CppClass c = UnityEngine.Material.GameClass;
        using var source = new GcHandle(from);
        using var made = new GcHandle(c.New());
        c.Method(".ctor", type).Invoke(made.Target, from);
        var material = new UnityEngine.Material(made.Target);
        UnityAsset.Keep(material, name);
        return material;
    }

    // The best one so far.
    sealed class Borrowed : System.IDisposable
    {
        GcHandle? keep;
        int score = int.MaxValue;

        public UnityEngine.Material? Material => keep == null ? null : new UnityEngine.Material(keep.Target);
        public int Keywords { get; private set; }

        public void Offer(UnityEngine.Material m)
        {
            // Not glass, and not what draws after everything solid.
            if (!m.HasProperty("_BaseMap") || m.renderQueue > 2500 || m.HasProperty("_Surface") && m.GetFloat("_Surface") != 0) return;
            int keywords = m.shaderKeywords?.Length ?? 0;
            // These paint light or colours on that the scene made for one thing.
            if (m.IsKeywordEnabled("_USECUSTOMLIGHTMAP") || m.IsKeywordEnabled("_USERGBTINTMAP")) return;
            int s = keywords + (m.shader?.name == Standard ? 0 : 1000);
            if (s >= score) return;
            keep?.Dispose();
            keep = new GcHandle(m);
            score = s;
            Keywords = keywords;
        }

        public void Dispose() => keep?.Dispose();
    }
}
