using System;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// Normal and roughness maps on a model, as PNG and as compressed .ktx, and filling a magazine that isn't in a gun.
static class Maps
{
    public static UnityEngine.GameObject? Shown;
    static GameModel? panel;

    public static void Remove()
    {
        panel?.Dispose();
        panel = null;
        Shown = null;
    }

    public static void Run(Action<string, bool> check)
    {
        panel = GameModel.BuiltIn("panel");
        UnityEngine.Transform head = Player.I!.Head!;
        float angle = MathF.Atan2(head.forward.x, head.forward.z);
        Shown = panel.Place(head.position + new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle)) * 0.8f, new Quaternion(0, MathF.Sin(angle / 2), 0, MathF.Cos(angle / 2)));
        UnityEngine.Mesh mesh = Shown.GetComponent<UnityEngine.MeshFilter>()!.sharedMesh!;
        check($"tangents: {mesh.tangents?.Length} for {mesh.vertexCount} points", mesh.tangents?.Length == mesh.vertexCount);
        // The picture's right is the panel's right, which is x here. Its up is normal x tangent times w; the normal points to -z, so w is -1.
        UnityEngine.Vector4 t = mesh.tangents![4];
        check($"a tangent is {t.x:0.00} {t.y:0.00} {t.z:0.00}, {t.w:0}", t.x > 0.99f && t.w == -1);

        using var keep = new GcHandle(Shown.GetComponent<UnityEngine.MeshRenderer>()!.sharedMaterials);
        var m = GameArray<UnityEngine.Material?>.From(keep.Target, GameItem.Object(UnityEngine.Material.From))!;
        bool On(UnityEngine.Material x) => x.IsKeywordEnabled("_NORMALMAP") && x.IsKeywordEnabled("_BASEALPHAMODE_PBRMAP") && !x.IsKeywordEnabled("_BASEALPHAMODE_ALPHAROUGH");
        check($"without maps: {string.Join(" ", m[0]!.shaderKeywords!)}", !m[0]!.IsKeywordEnabled("_NORMALMAP"));
        check("with maps, the shader's switches are on", On(m[1]!) && (Pc.Is || On(m[2]!)));
        foreach (string map in (string[])["_BaseMap", "_BumpMap", "_PbrMap"])
            for (int i = 1; i <= (Pc.Is ? 1 : 2); i++)   // the second is from .ktx files, which PCs can't show
            {
                var texture = new UnityEngine.Texture2D(m[i]!.GetTexture(UnityEngine.Shader.PropertyToID(map))!.Ptr);
                UnityEngine.TextureFormat expected = i == 1 ? UnityEngine.TextureFormat.RGBA32 : UnityEngine.TextureFormat.ASTC_6x6;
                bool srgb = UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsSRGBFormat(texture.graphicsFormat);
                check($"{m[i]!.name} {map}: {texture.name} {texture.width}, {texture.format}, {texture.mipmapCount} sizes, colours {srgb}",
                    texture is { width: 128, mipmapCount: 8 } && (i == 1 && map == "_BaseMap" || texture.format == expected) && srgb == (map == "_BaseMap"));
            }
        try
        {
            GameTexture.Free(GameTexture.BuiltIn("panel.png", TextureKind.Normal));
            check("a brown picture isn't a normal map", false);
        }
        catch (System.IO.InvalidDataException e)
        {
            check($"a brown picture isn't a normal map: {e.Message}", true);
        }
        try
        {
            GameTexture.Free(GameTexture.FromBytes(Cut(), TextureKind.RoughMetal, "half"));
            check("half a .ktx", false);
        }
        catch (System.IO.InvalidDataException e)
        {
            check($"half a .ktx: {e.Message}", true);
        }
        Loose(check, head.position);
    }

    static byte[] Cut()
    {
        using System.IO.Stream s = typeof(Maps).Assembly.GetManifestResourceStream("models/panel.ktx")!;
        var bytes = new byte[s.Length / 2];
        s.ReadExactly(bytes);
        return bytes;
    }

    static void Loose(Action<string, bool> check, Vector3 near)
    {
        ItemDef item = GameItems.Find("extref://footlong.base/Magazine_PM_30rd")!;
        UnityEngine.GameObject made = GameItems.Spawn(item, near + new Vector3(0, 0.4f, 0))!;
        GameItems.KeepOutOfStorage(made);
        var keep = new GcHandle(made);
        GameLoop.After(0.3f, () =>
        {
            Magazine magazine = made.GetComponentInChildren<Magazine>()!;
            int before = magazine.RoundCount(), added = GameGuns.FillUp(magazine);
            check($"a loose magazine: {before} rounds, {added} added, now {magazine.RoundCount()} of {GameItems.NameOf(magazine.RoundHolder!.GetRound(0)!.def!)}",
                magazine.RoundCount() == 30 && added == 30 - before);
            check("and full is full", GameGuns.FillUp(magazine) == 0);
            UnityEngine.Object.Destroy(made);
            keep.Dispose();
        });
    }
}
