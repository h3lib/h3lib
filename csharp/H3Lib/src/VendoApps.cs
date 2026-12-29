using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using H3Game.TMPro;
using H3Lib.Unity;
using App = H3Game.Footlong.VendOS.App;
using FivR = H3Game.Footlong.VendOS.FivR.FivR;
using HighFiveCounter = H3Game.Footlong.VendOS.FivR.HighFiveCounter;
using VendOS = H3Game.Footlong.VendOS.VendOS;
using UnityEngine = H3Game.UnityEngine;

namespace H3Lib;

// What VendoApps.Add makes. Icon null keeps FivR's; Text (TextMeshPro rich text) null or empty
// leaves FivR's page alone.
public sealed record AppSpec(string Name, Color Color, UnityEngine.Sprite? Icon = null, string? Text = null);

// Adding apps to a vendo (Footlong.VendOS). The same steps as h3lib's C++ h3lib::vendo.
//
// An app is a copy of the FivR app (the simplest one) with its App fields changed: name, colour,
// icon. Its view keeps FivR's Background, hides FivR's Image and reuses FivR's "Text (TMP)" for a
// text page. Swapping the component or adding new UI crashed VendOS.Start.
//
// Call these from a VendOS.Start hook, BEFORE calling the original: VendOS picks the app up with the
// others while it starts.
//
//   VendoApps.Add(new VendOS(self), new AppSpec("MYAPP", new Color(0.2f, 0.6f, 0.3f), icon, "Hello"));
//   origStart(self, method);
//
// Game exceptions come out as Il2CppException, so call from inside the hook's try block.
public static unsafe class VendoApps
{
    // Optional: finds the classes used below, so that a missing one throws in OnLoad, not in the hook.
    public static void Init()
    {
        _ = VendOS.GameClass;
        _ = App.GameClass;
        _ = FivR.GameClass;
        _ = HighFiveCounter.GameClass;
        _ = TMP_Text.GameClass;
        _ = UnityEngine.Object.GameClass;
        _ = UnityEngine.Component.GameClass;
        _ = UnityEngine.GameObject.GameClass;
        _ = UnityEngine.Behaviour.GameClass;
        _ = UnityEngine.RectTransform.GameClass;
        _ = UnityEngine.Texture2D.GameClass;
        _ = UnityEngine.Sprite.GameClass;
    }

    // All the steps in one go. Null if it failed (logged) or an app with that name is already there.
    public static App? Add(VendOS vendos, AppSpec spec)
    {
        UnityEngine.Transform? container = Container(vendos);
        if (container == null || Find(container, spec.Name) != null) return null;
        App? app = CopyFivR(container, spec.Name);
        if (app == null) return null;
        SetNameColor(app, spec.Name, spec.Color);
        if (spec.Icon != null) app._appIcon = spec.Icon;
        if (!string.IsNullOrEmpty(spec.Text)) SetTextPage(vendos, app, spec.Text);
        return app;
    }

    // --- the steps Add takes, for mods that need to stop or log in between ---------------------

    // VendOS._appContainer, the parent of every app; logs if null.
    public static UnityEngine.Transform? Container(VendOS vendos)
    {
        UnityEngine.Transform? container = vendos._appContainer;
        if (container == null) Log.Error("VendOS has no _appContainer");
        return container;
    }

    // The direct child of the container with that name, or null.
    public static UnityEngine.Transform? Find(UnityEngine.Transform container, string name)
    {
        int n = container.childCount;
        for (int i = 0; i < n; i++)
            if (container.GetChild(i) is { } child && child.name == name) return child;
        return null;
    }

    // Copies FivR under its own parent, right after it, and names the GameObject.
    public static App? CopyFivR(UnityEngine.Transform container, string name)
    {
        FivR? fivr = FivR.From(container.GetComponentInChildren(FivR.GameClass.TypeObject, true));
        if (fivr == null)
        {
            Log.Error("no FivR app to copy");
            return null;
        }
        UnityEngine.Transform from = fivr.transform!;
        // instantiateInWorldSpace=false keeps FivR's local position and scale.
        App? copy = App.From(UnityEngine.Object.Instantiate(fivr, from.parent, false));
        if (copy == null) return null;
        copy.gameObject!.name = name;
        copy.transform!.SetSiblingIndex(from.GetSiblingIndex() + 1);
        return copy;
    }

    // App._appName (the string is kept alive) and App._appColor.
    public static void SetNameColor(App app, string name, Color color)
    {
        App.GameClass.Field("_appName").SetObject(app, GcHandle.KeepForever(Il2Cpp.String(name)));
        app._appColor = color;
    }

    // Hides the view's Image, disables FivR's HighFiveCounter and slap detection, and stretches the reused text over the
    // view with a 5% margin: white, top-left, in the size of the vendo's first text (6 if none).
    // Returns that font size.
    public static float SetTextPage(VendOS vendos, App app, string text)
    {
        nint tmpType = TMP_Text.GameClass.TypeObject;
        float size = TMP_Text.From(vendos.GetComponentInChildren(tmpType, true))?.fontSize ?? 6;

        // FivR's view: Background, Image (the hand), Text (TMP). Keep the background, hide the image.
        UnityEngine.Transform view = app.transform!;
        int n = view.childCount;
        for (int i = 0; i < n; i++)
        {
            UnityEngine.Transform child = view.GetChild(i)!;
            string name = child.name;
            Log.Info($"  view child '{name}'");
            if (name == "Image") child.gameObject!.SetActive(false);
        }

        // HighFiveCounter writes the high-five count into that same text in its Start, which runs after
        // this and would replace the page with "1". A disabled behaviour never gets Start.
        if (HighFiveCounter.From(app.GetComponentInChildren(HighFiveCounter.GameClass.TypeObject, true)) is { } counter)
        {
            counter.enabled = false;
            Log.Info("  disabled FivR's HighFiveCounter");
        }

        StopHighFives(app);

        TMP_Text? tmp = TMP_Text.From(app.GetComponentInChildren(tmpType, true));
        if (tmp == null)
        {
            Log.Error("FivR copy has no text to reuse");
            return size;
        }
        // Anchors are fractions of the view, so this doesn't depend on the canvas scale.
        var rect = new UnityEngine.RectTransform(tmp.transform!);
        rect.anchorMin = new Vector2(0.05f, 0.05f);
        rect.anchorMax = new Vector2(0.95f, 0.95f);
        rect.offsetMin = new Vector2(0, 0);
        rect.offsetMax = new Vector2(0, 0);

        tmp.fontSize = size;
        tmp.color = new Color(1, 1, 1);
        tmp.alignment = TextAlignmentOptions.TopLeft;
        tmp.text = text;
        return size;
    }

    // FivR.Update watches the player's hands and high-fives the page when it's slapped. Skip it for our
    // copies. (Disabling the component instead, as H3Lib 0.5.1 did, takes the app off the home screen.)
    static readonly HashSet<nint> noHighFives = new();
    static delegate* unmanaged<nint, nint, void> origFivRUpdate;

    static void StopHighFives(App app)
    {
        if (MonoLayer.Active)
        {
            if (noHighFives.Count == 0)
                Hook.Before(FivR.Methods.Update, (FivR page, HookCall call) => { if (noHighFives.Contains(page)) call.Skip(); });
        }
        else if (origFivRUpdate == null)
            Hook.Install(FivR.Methods.Update,
                (delegate* unmanaged<nint, nint, void>)&FivRUpdateHook, o => origFivRUpdate = (delegate* unmanaged<nint, nint, void>)o);
        // Kept alive so that its address never becomes another FivR's.
        noHighFives.Add(GcHandle.KeepForever(app));
        Log.Info("  turned off FivR's high-five detection");
    }

    [UnmanagedCallersOnly]
    static void FivRUpdateHook(nint self, nint method)
    {
        if (!noHighFives.Contains(self)) Original.Run(FivR.Methods.Update, (nint)origFivRUpdate, self);
    }

    // --- sprites --------------------------------------------------------------------------------

    // A Sprite from RGBA pixels, bottom row first (Unity's order). The texture is RGBA32 with mipmaps
    // and its CPU copy is dropped after upload, like the game's own icons: a readable single-mip ARGB32
    // texture crashed Unity when used as an app icon. Width and height should be powers of two.
    // The texture and sprite are kept for the rest of the game. Null on failure (logged).
    public static UnityEngine.Sprite? MakeSprite(int width, int height, ReadOnlySpan<Color32> pixels)
    {
        if (width <= 0 || height <= 0 || pixels.Length != (long)width * height)
            throw new ArgumentException($"{pixels.Length} pixels for a {width}x{height} sprite");

        UnityEngine.Texture2D tex = NewTexture(width, height);
        GameArray<Color32> array = GameArray.Of(Il2CppClass.Find("UnityEngine", "Color32"), pixels);
        using (new GcHandle(array)) tex.SetPixels32(array);
        return SpriteOf(tex);
    }

    internal static UnityEngine.Texture2D NewTexture(int width, int height)
    {
        Il2CppClass texClass = UnityEngine.Texture2D.GameClass;
        var tex = new UnityEngine.Texture2D(GcHandle.KeepForever(texClass.New()));
        int format = (int)UnityEngine.TextureFormat.RGBA32;
        bool mipmaps = true;
        texClass.Method(".ctor", "System.Int32", "System.Int32", "UnityEngine.TextureFormat", "System.Boolean")
            .Invoke(tex, Arg.Of(&width), Arg.Of(&height), Arg.Of(&format), Arg.Of(&mipmaps));
        return tex;
    }

    // Uploads the texture and makes a sprite of all of it.
    internal static UnityEngine.Sprite? SpriteOf(UnityEngine.Texture2D tex)
    {
        tex.Apply(true, true);   // updateMipmaps, makeNoLongerReadable

        UnityEngine.Sprite? sprite = UnityEngine.Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        GcHandle.KeepForever(sprite);
        if (sprite == null || sprite.texture != tex)
        {
            Log.Error("no sprite, or it doesn't point back at its texture; not using it");
            return null;
        }
        // Or Unity throws them away on the way to a raid, and every icon is white from then on.
        tex.hideFlags = sprite.hideFlags = UnityEngine.HideFlags.DontUnloadUnusedAsset;
        return sprite;
    }
}
