using H3Lib.Unity;
using GameUI = H3Game.UnityEngine.UI;
using UnityEngine = H3Game.UnityEngine;

namespace H3Lib;

// Making UI objects from nothing.
static class Ui
{
    // Whether the game object still exists: not collected, and not destroyed by Unity.
    public static bool IsAlive(GcHandle? handle) =>
        handle?.Target is { } p and not 0 && UnityEngine.Object.IsNativeObjectAlive(new UnityEngine.Object(p));

    public static UnityEngine.GameObject NewObject(string name, UnityEngine.Transform parent)
    {
        nint raw = UnityEngine.GameObject.GameClass.New();
        UnityEngine.GameObject.GameClass.Method(".ctor", "System.String").Invoke(raw, Il2Cpp.String(name));
        var go = new UnityEngine.GameObject(raw);
        using var keep = new GcHandle(raw);
        go.layer = parent.gameObject!.layer;
        go.AddComponent(UnityEngine.RectTransform.GameClass.TypeObject);   // replaces the plain Transform
        go.transform!.SetParent(parent, false);
        Fill(go.transform);
        return go;
    }

    public static GameUI.Image NewImage(string name, UnityEngine.Transform parent, Color color)
    {
        UnityEngine.GameObject go = NewObject(name, parent);
        var image = new GameUI.Image(go.AddComponent(GameUI.Image.GameClass.TypeObject)!);
        image.color = color;
        return image;
    }

    // Covers its whole parent.
    public static void Fill(UnityEngine.Transform t)
    {
        var rect = new UnityEngine.RectTransform(t);
        rect.anchorMin = rect.offsetMin = rect.offsetMax = new Vector2(0, 0);
        rect.anchorMax = new Vector2(1, 1);
    }

    // The size a row or page gives it.
    public static void SetSize(UnityEngine.GameObject go, float width, float height)
    {
        var size = new GameUI.LayoutElement(go.AddComponent(GameUI.LayoutElement.GameClass.TypeObject)!);
        size.minWidth = size.preferredWidth = width;
        size.minHeight = size.preferredHeight = height;
        size.flexibleWidth = size.flexibleHeight = 0;   // or the control's own layout asks for the whole page
    }

    // Items get the size they ask for, no more.
    public static void Arrange(GameUI.HorizontalOrVerticalLayoutGroup layout)
    {
        layout.spacing = 6;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;
    }
}
