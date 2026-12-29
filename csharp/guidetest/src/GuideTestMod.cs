using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using H3Game;
using H3Game.Footlong;
using H3Game.Footlong.SharedUI;
using H3Game.TMPro;
using H3Game.UnityEngine;
using H3Lib;
using H3Lib.Unity;
using App = H3Game.Footlong.VendOS.App;
using Object = H3Game.UnityEngine.Object;
using State = H3Game.Footlong.WristMenuStateHandler_WristMenuState;
using VendOS = H3Game.Footlong.VendOS.VendOS;

namespace GuideTest;

// Runs the examples of docs/learn as they are in the guide, presses their buttons, and takes the guide's pictures.
// guidetest.cfg, or apptest.cfg, which tools/test-retubed.ps1 writes:
//   load=wrist_buttons,vendo_app   only the examples of these pages, or one as wrist_buttons_11; without it, all
//   pictures=wrist-buttons,message photos to take: guidetest-<name>.png in ModData
//   press=on                       presses everything the examples put on the wrist menu
// "[GuideTest] guide test done, 0 failed" ends it. An example that fails also has a line with an E in the log.
public sealed class GuideTestMod : Mod
{
    static int failed;
    static string[] pictures = [];
    static string scene = "";
    static bool press;

    const State Mods = (State)1000;   // WristMenu's own page

    protected override void OnLoad()
    {
        string own = ModData.Combine("guidetest.cfg");
        Config wanted = Config.Load(File.Exists(own) ? own : ModData.Combine("apptest.cfg"));
        string[] only = List(wanted.Get("load"));
        pictures = List(wanted.Get("pictures"));
        press = wanted.GetBool("press", false);
        int count = 0;
        foreach (Type example in typeof(GuideTestMod).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(Mod)) && t != typeof(GuideTestMod)).OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            string name = example.Namespace!, page = name[..name.LastIndexOf('_')];
            if (only.Length > 0 && !only.Contains(page) && !only.Contains(name)) continue;
            count++;
            try
            {
                example.GetMethod("OnLoad", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(Activator.CreateInstance(example), null);
            }
            catch (TargetInvocationException e)
            {
                Check($"{name} loads: {e.InnerException}", false);
            }
        }
        Check($"{count} examples loaded", count > 0);
        GameLoop.WhenSceneChanges(now => scene = now.Name ?? "");
        GameTask.Run(Go);
    }

    static string[] List(string? text) => (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    static void Check(string what, bool ok)
    {
        if (!ok) failed++;
        Log.Info($"{(ok ? "ok" : "FAILED")}: {what}");
    }

    static async GameTask Go()
    {
        await GameTask.Until(() => scene == "Hub");
        GamePlayer.Invincible = true;
        await GameTask.Seconds(14);   // the auto hub mod moves the player for a while
        foreach (string name in pictures) await Try(name, () => Picture(name));
        if (press) await Try("pressing", PressAll);
        await GameTask.Seconds(3);
        Log.Info($"guide test done, {failed} failed");
    }

    static async GameTask Try(string name, Func<GameTask> what)
    {
        try
        {
            await what();
        }
        catch (Exception e)
        {
            Log.Error(name, e);
            Check($"{name} runs to its end", false);
        }
    }

    // --- the examples' buttons ---------------------------------------------------------------------------

    static async GameTask PressAll()
    {
        Transform mods = await OpenMods();
        Transform list = mods.Find("H3Lib Scroll")!;
        // Loads another scene, so last.
        ReactiveButton[] all = Below<ReactiveButton>(list).OrderBy(b => Label(b) == "To the range").ToArray();
        bool ranged = all.Any(b => Label(b) == "To the range");
        Log.Info($"{all.Length} buttons");
        foreach (ReactiveButton button in all)
        {
            if (!button.gameObject!.activeInHierarchy) continue;   // hidden by ShownWhen
            string label = Label(button);
            Log.Info($"pressing '{label}'");
            Press(button);
            await GameTask.Seconds(0.6f);
            Transform? page = Enumerable.Range(0, mods.childCount).Select(i => mods.GetChild(i)!).FirstOrDefault(t => t.name!.StartsWith("H3Lib page ") && t.gameObject!.activeSelf);
            if (page == null) continue;
            foreach (ReactiveButton row in Below<ReactiveButton>(page).Skip(1).Where(b => b.gameObject!.activeInHierarchy).ToArray())
            {
                Log.Info($"pressing '{label}' > '{Label(row)}'");
                Press(row);
                await GameTask.Seconds(0.4f);
            }
            Press(Below<ReactiveButton>(page)[0]);
            await GameTask.Seconds(0.3f);
            Check($"'{label}' goes back to the list", list.gameObject!.activeInHierarchy);
        }
        await GameTask.Seconds(15);
        if (ranged) Check($"in the range: {scene}", scene.Contains("Range"));
    }

    static string Label(ReactiveButton b) => b.GetComponentInChildren<TMP_Text>(true)?.text ?? "?";

    // What the game's pointers call. It doesn't look at the pointer's data.
    static void Press(ReactiveButton button) => button.OnPointerClick(null);

    static List<T> Below<T>(Transform t) where T : Component, IWrapper<T> => Things<T>(t.gameObject!);

    static unsafe List<T> Things<T>(GameObject o) where T : Component, IWrapper<T>
    {
        nint array = o.GetComponentsInternal(T.GameClass.TypeObject, true, true, true, false, 0);
        return [.. Enumerable.Range(0, (int)Il2Cpp.ArrayLength(array)).Select(i => T.From(Il2Cpp.ArrayData<nint>(array)[i])!)];
    }

    static async GameTask<Transform> OpenMods()
    {
        WristMenuManager menu = GameObjects.All<WristMenuManager>(true).First(m => m.wristMenuOpen != null);
        Transform t = menu.wristMenuOpen!.transform!, head = GamePlayer.Head!;
        // As the game does when the player takes the menu off the wrist and leaves it in the air.
        Vector3 at = head.position + GamePlayer.Facing * 0.5f;
        menu.worldLockedUIRoot!.SetActive(true);
        menu.nonWorldLockedUIRoot!.SetActive(false);
        t.SetParent(null, true);
        t.position = at;
        t.LookAt(at + (at - head.position));
        menu.worldLockedPos = at;
        menu.worldLockedRot = t.rotation;
        menu.worldLockedForward = t.forward;
        menu.worldLockedIsClosing = false;
        menu.worldLocked = true;
        menu.open = true;
        await GameTask.Seconds(1.5f);
        Press(Below<WristMenuStateButton>(t).Single(b => b._wristMenuState == Mods).GetComponent<ReactiveButton>()!);
        await GameTask.Seconds(0.5f);
        return t.GetComponentInChildren<WristMenuStateHandler>(true)!._pages!.First(p => p!.State == Mods)!.transform!;
    }

    // --- pictures ----------------------------------------------------------------------------------------

    static async GameTask Picture(string name)
    {
        switch (name)
        {
            case "wrist-buttons":
            case "settings-page":
                Transform mods = await OpenMods();
                if (name == "settings-page")
                {
                    Press(Below<ReactiveButton>(mods).First(b => Label(b) == "My Mod"));
                    await GameTask.Seconds(0.6f);
                    Press(Below<ReactiveButton>(mods).First(b => Label(b).StartsWith("Change gravity")));
                    await GameTask.Seconds(0.6f);
                }
                Transform menu = mods.root!;
                await Shoot(name, mods.position - menu.forward * 0.36f, mods.position, 900, 700);
                if (name == "settings-page") Press(Below<ReactiveButton>(mods).First(b => Label(b).StartsWith("Change gravity")));
                WristMenu.Close();
                await GameTask.Seconds(1);
                break;
            case "message":
                GameMessage.Show("Sosig down", "That makes 1.");
                await GameTask.Seconds(1.2f);
                Toast toast = GameObjects.All<Toast>().First();
                await Shoot(name, H3Game.UnityEngine.Camera.main!.transform!.position, toast.transform!.position, 900, 500, 40);
                break;
            case "models":
                GameModel ball = GameModel.Ball(0.1f, new Color(1, 0.3f, 0.1f)), box = GameModel.Box(new Vector3(0.12f, 0.12f, 0.12f), new Color(0.2f, 0.5f, 0.9f));
                Vector3 side = GamePlayer.Head!.right, there = GamePlayer.Head!.position + GamePlayer.Facing * 0.7f - Vector3.up * 0.1f;
                GameObject[] made = [ball.Place(there - side * 0.12f), box.Place(there + side * 0.12f, GamePlayer.Head.rotation)];
                await Shoot(name, GamePlayer.Head.position, there, 900, 500, 45);
                foreach (GameObject o in made) Object.Destroy(o);
                break;
            case "hub-page":
                await BoardPage("My Mod");
                Transform text = GameObjects.All<TMP_Text>().First(t => t.enableAutoSizing && Under(t.transform!, "Hub Board")).transform!;
                await Shoot(name, text.position - text.forward * 2.6f + Vector3.up * 0.7f, text.position + Vector3.up * 0.7f, 900, 700);
                break;
            default:   // an app of the vendo: vendo-app=MYMOD
                string app = name.Split('=')[1];
                VendOS os = GameObjects.All<VendOS>().First(v => v.gameObject!.activeInHierarchy);
                App found = GameObjects.All<App>(true).First(a => a._appName == app && a.transform!.IsChildOf(os.transform!));
                os.NavigateAppState(found, 0);
                await GameTask.Seconds(1);
                Transform screen = os.transform!;
                Rect r = new RectTransform(screen).rect;
                Vector3 middle = screen.TransformPoint(new Vector3(r.x + r.width / 2, r.y + r.height / 2, 0));
                await Shoot(name.Split('=')[0], middle - screen.forward * (256 * screen.lossyScale.y * 1.25f), middle, 1024, 576);
                break;
        }
    }

    static bool Under(Transform? t, string root)
    {
        while (t != null && t.name != root) t = t.parent;
        return t != null;
    }

    static TMP_Text? OnBoard(Func<string, bool> right) => GameObjects.All<TMP_Text>().FirstOrDefault(t => t.text is { } s && right(s) && Under(t.transform!, "Hub Board"));

    // Presses > with a hand, as a player does.
    static async GameTask BoardPage(string title)
    {
        for (int i = 0; i < 20 && OnBoard(s => s == $"<b>{title}</b>") == null; i++)
        {
            GamePlayer.Teleport(new Vector3(2, 0, 5.6f), new Vector3(0, 0, 1));
            await GameTask.Seconds(0.7f);
            Vector3 next = OnBoard(s => s == ">")!.transform!.position;
            GamePlayer.Teleport(GamePlayer.Position + next - GamePlayer.Hand(ControllerHand.Right)!.position);
            await GameTask.Seconds(0.3f);
        }
        GamePlayer.Teleport(new Vector3(2, 0, 4.5f), new Vector3(0, 0, 1));
        await GameTask.Seconds(0.7f);
        Check($"the board has the page {title}", OnBoard(s => s == $"<b>{title}</b>") != null);
    }

    static async GameTask Shoot(string name, Vector3 from, Vector3 at, int width, int height, float angle = 50)
    {
        RenderTexture target = NewTarget(width, height);
        GameObject go = NewCamera();
        go.transform!.position = from;
        go.transform.LookAt(at);
        var camera = go.AddComponent<Camera>();
        camera.fieldOfView = angle;
        camera.nearClipPlane = 0.01f;
        camera.stereoTargetEye = StereoTargetEyeMask.None;
        camera.targetTexture = target;
        await GameTask.Seconds(0.3f);
        RenderTexture? before = RenderTexture.active;
        RenderTexture.active = target;
        Texture2D picture = NewPicture(width, height);
        picture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        RenderTexture.active = before;
        File.WriteAllBytes(ModData.Combine($"guidetest-{name}.png"), Bytes(ImageConversion.EncodeToPNG(picture)));
        Object.Destroy(picture);
        Object.Destroy(go);
        Log.Info($"picture {name}");
    }

    // The wrappers have no constructors with these.
    static unsafe RenderTexture NewTarget(int width, int height)
    {
        int depth = 24;
        nint made = GcHandle.KeepForever(RenderTexture.GameClass.New());
        RenderTexture.GameClass.Method(".ctor", "System.Int32", "System.Int32", "System.Int32").Invoke(made, Arg.Of(&width), Arg.Of(&height), Arg.Of(&depth));
        return new RenderTexture(made);
    }

    static unsafe Texture2D NewPicture(int width, int height)
    {
        int format = (int)TextureFormat.RGBA32;
        bool mips = false;
        nint made = Texture2D.GameClass.New();
        Texture2D.GameClass.Method(".ctor", "System.Int32", "System.Int32", "UnityEngine.TextureFormat", "System.Boolean")
            .Invoke(made, Arg.Of(&width), Arg.Of(&height), Arg.Of(&format), Arg.Of(&mips));
        return new Texture2D(made);
    }

    static GameObject NewCamera()
    {
        nint made = GameObject.GameClass.New();
        GameObject.GameClass.Method(".ctor", "System.String").Invoke(made, Il2Cpp.String("GuideTestCamera"));
        return new GameObject(made);
    }

    static unsafe byte[] Bytes(nint array) => new ReadOnlySpan<byte>(Il2Cpp.ArrayData<byte>(array), (int)Il2Cpp.ArrayLength(array)).ToArray();
}
