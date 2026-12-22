using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using H3Lib;
using H3Lib.Unity;
using App = H3Game.Footlong.VendOS.App;
using VendOS = H3Game.Footlong.VendOS.VendOS;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// The app under test.
sealed class DemoApp : VendoApp
{
    public static DemoApp? First;
    public int Pressed;
    public VendoButton? Press;
    public VendoText? Status;

    public DemoApp() : base("TESTR", new Color(0.85f, 0.35f, 0.15f)) => First ??= this;

    protected override void Build(VendoPage page)
    {
        AppTestMod.Canvases(VendOS, "before VendOS.Start");
        page.Title("Test app");
        page.Text("Built from nothing with <b>H3Lib</b>.");
        Status = page.Text("Not pressed yet.");
        Press = page.Button("Press me", () => Status!.Text = $"Pressed {++Pressed} times.");
        page.Button("Throws", () => throw new InvalidOperationException("on purpose"));
    }
}

// Opens the app on the hub vendo by clicking, clicks its buttons, and takes pictures of the vendo
// (<ModData>/apptest-*.png). Clicks go through the vendo's own "shoot the screen" code, so they pass
// the canvas and raycasters like a real one.
public sealed unsafe class AppTestMod : Mod
{
    static delegate* unmanaged<nint, nint, void> origUpdate;
    static int frame;
    static bool done;

    protected override void OnLoad()
    {
        VendoApp.Register<DemoApp>();
        origUpdate = (delegate* unmanaged<nint, nint, void>)Hook.Install(H3Game.Footlong.Player.Methods.Update, (delegate* unmanaged<nint, nint, void>)&UpdateHook);
        Log.Info("hooked");
    }

    [UnmanagedCallersOnly]
    static void UpdateHook(nint self, nint method)
    {
        origUpdate(self, method);
        if (done || DemoApp.First?.App is null) return;
        try
        {
            Step(DemoApp.First, ++frame);
        }
        catch (Exception e)
        {
            Log.Error($"step {frame}", e);
        }
    }

    static void Step(DemoApp demo, int n)
    {
        VendOS os = demo.VendOS;
        UnityEngine.UI.Button Launcher() => new(Launchers(os).First(l => l._app == demo.App).GetComponent(UnityEngine.UI.Button.GameClass.TypeObject)!);
        switch (n)
        {
            case 100:
                Log.Info($"launchers: {string.Join(", ", Launchers(os).Select(l => l._app?._appName))}");
                StartCamera(os);
                break;
            case 110: Shot("home"); Canvases(os, "settled"); break;
            case 120: Click(os, Launcher().transform!); break;
            case 180:
                Log.Info($"after clicking the launcher: open {demo.App.IsCurrentApp}");
                if (!demo.App.IsCurrentApp) Launcher().onClick!.Invoke();
                break;
            case 240:
                Log.Info($"open {demo.App.IsCurrentApp}, active {demo.App.gameObject!.activeInHierarchy}");
                Shot("app");
                Click(os, demo.Press!.Component.transform!);
                break;
            case 300:
                Log.Info($"after clicking the button: pressed {demo.Pressed}, '{demo.Status!.Text}'");
                demo.Press!.Component.onClick!.Invoke();
                Log.Info($"after onClick.Invoke: pressed {demo.Pressed}");
                break;
            case 310: Shot("pressed"); break;
            case 320: new UnityEngine.UI.Button(demo.Press!.Component.transform!.parent!.GetChild(5)!.GetComponent(UnityEngine.UI.Button.GameClass.TypeObject)!).onClick!.Invoke(); break;
            case 330: os.NavigateHome(); break;
            case 390:
                Log.Info($"home again: app open {demo.App.IsCurrentApp}, current {os.CurrentApp?.name}");
                demo.Open();
                break;
            case 450:
                Log.Info($"Open(): open {demo.App.IsCurrentApp}");
                Click(os, demo.Press!.Component.transform!);
                break;
            case 480:
                Log.Info($"after clicking the button again: pressed {demo.Pressed}");
                done = true;
                Log.Info("app test done");
                break;
        }
    }

    static H3Game.Footlong.VendOS.Home.AppLauncher[] Launchers(VendOS os)
    {
        nint a = os._appContainer!.gameObject!.GetComponentsInternal(H3Game.Footlong.VendOS.Home.AppLauncher.GameClass.TypeObject, true, true, true, false, 0);
        return Enumerable.Range(0, (int)Il2Cpp.ArrayLength(a)).Select(i => new H3Game.Footlong.VendOS.Home.AppLauncher(Il2Cpp.ArrayData<nint>(a)[i])).ToArray();
    }

    public static void Canvases(VendOS os, string when)
    {
        var h = os._shootUIHandler!;
        nint a = H3Game.Footlong.SharedUI.GetHitToUISpace.GameClass.Field("_canvases").GetObject(h);
        nint d = H3Game.Footlong.SharedUI.GetHitToUISpace.GameClass.Field("_canvasesWithRaycasters").GetObject(h);
        string names = a == 0 ? "null" : string.Join(", ", Enumerable.Range(0, (int)Il2Cpp.ArrayLength(a)).Select(i => UnityEngine.Canvas.From(Il2Cpp.ArrayData<nint>(a)[i])?.name ?? "null"));
        Log.Info($"shoot handler {when}: on {h.name}, canvases [{names}], raycasters {(d == 0 ? "null" : Il2Cpp.ClassOf(d).Name + " count " + *(int*)(d + 24) + "/" + *(int*)(d + 32))}");
    }

    static void Click(VendOS os, UnityEngine.Transform t)
    {
        os._shootUIHandler!.SendClick(Center(t));
    }

    // --- pictures ------------------------------------------------------------------------------

    static UnityEngine.RenderTexture? target;

    // A second camera straight in front of the vendo's screen, drawing into a texture.
    static void StartCamera(VendOS os)
    {
        nint rt = GcHandle.KeepForever(UnityEngine.RenderTexture.GameClass.New());
        int w = 1024, h = 576, depth = 24;
        UnityEngine.RenderTexture.GameClass.Method(".ctor", "System.Int32", "System.Int32", "System.Int32").Invoke(rt, Arg.Of(&w), Arg.Of(&h), Arg.Of(&depth));
        target = new UnityEngine.RenderTexture(rt);

        nint raw = UnityEngine.GameObject.GameClass.New();
        UnityEngine.GameObject.GameClass.Method(".ctor", "System.String").Invoke(raw, Il2Cpp.String("AppTestCamera"));
        var go = new UnityEngine.GameObject(raw);
        var cam = new UnityEngine.Camera(go.AddComponent(UnityEngine.Camera.GameClass.TypeObject)!);
        UnityEngine.Transform screen = os.transform!;
        float height = 256 * screen.lossyScale.y;
        go.transform!.position = Center(screen) - screen.forward * (height * 1.25f);
        go.transform.rotation = screen.rotation;
        cam.fieldOfView = 50;
        cam.nearClipPlane = 0.01f;
        cam.stereoTargetEye = UnityEngine.StereoTargetEyeMask.None;
        cam.targetTexture = target;
        Log.Info($"screen {F(height)} m high, camera at {go.transform.position}");
    }

    static void Shot(string name)
    {
        UnityEngine.RenderTexture? before = UnityEngine.RenderTexture.active;
        UnityEngine.RenderTexture.active = target;
        nint raw = UnityEngine.Texture2D.GameClass.New();
        int w = 1024, h = 576, format = (int)UnityEngine.TextureFormat.RGBA32;
        bool mips = false;
        UnityEngine.Texture2D.GameClass.Method(".ctor", "System.Int32", "System.Int32", "UnityEngine.TextureFormat", "System.Boolean")
            .Invoke(raw, Arg.Of(&w), Arg.Of(&h), Arg.Of(&format), Arg.Of(&mips));
        var tex = new UnityEngine.Texture2D(raw);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        UnityEngine.RenderTexture.active = before;
        nint png = UnityEngine.ImageConversion.EncodeToPNG(tex);
        File.WriteAllBytes(ModData.Combine($"apptest-{name}.png"), new ReadOnlySpan<byte>(Il2Cpp.ArrayData<byte>(png), (int)Il2Cpp.ArrayLength(png)).ToArray());
        UnityEngine.Object.Destroy(tex);
        Log.Info($"picture {name}");
    }

    // The middle of a UI element in the world, wherever its pivot is.
    static Vector3 Center(UnityEngine.Transform t)
    {
        Rect r = new UnityEngine.RectTransform(t).rect;
        return t.TransformPoint(new Vector3(r.x + r.width / 2, r.y + r.height / 2, 0));
    }

    static string F(float v) => v.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
}
