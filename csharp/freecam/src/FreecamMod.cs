using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using H3Lib;
using H3Lib.Unity;
using UnityEngine = H3Game.UnityEngine;

namespace Freecam;

// A camera that is nobody's: it sees the game and changes nothing in it. tools/freecam.ps1 is the window on the PC. They talk
// through files in ModData, as Venture shows that folder to both:
//   testfreecam-in.txt      from the window, about 20 times a second: count right up forward yaw pitch follow resets ;
//   testfreecam-0 to 3.jpg  from here, one after another, each with its number and "CAM!" after the picture
// It only draws while the window is there and not minimised, so a run nobody watches is not slower.
public sealed unsafe class FreecamMod : Mod
{
    const int Width = 854, Height = 480, Quality = 70, Slots = 4;
    const float Interval = 1 / 10f;

    static readonly string input = ModData.Combine("testfreecam-in.txt");
    static UnityEngine.GameObject? thing;
    static UnityEngine.Camera? camera;
    static UnityEngine.RenderTexture? target;
    static UnityEngine.Texture2D? copy;

    static Vector3 at, move;
    static float yaw, pitch, turned, tilted;   // the window counts how far it was dragged in all; the last two are how much of that we did
    static bool follow, placed;
    static int count = -1, resets, number, drawing;
    static float now, heard = -100, looked = -100, drawn = -100;
    static double reading, packing, watchedTime, otherTime;   // milliseconds, for the log
    static int pictures, watchedFrames, otherFrames;
    static float told;
    static Task writing = Task.CompletedTask;

    protected override void OnLoad() => GameLoop.EveryFrame(Frame);

    static void Frame()
    {
        float passed = MathF.Min(UnityEngine.Time.unscaledDeltaTime, 0.1f);
        now += passed;
        bool watched = now - heard < 2;
        if (watched) (watchedTime, watchedFrames) = (watchedTime + passed * 1000, watchedFrames + 1);
        else (otherTime, otherFrames) = (otherTime + passed * 1000, otherFrames + 1);
        if (now - told > 20) Tell();
        if (now - looked > (watched ? 0.04f : 0.5f))
        {
            looked = now;
            Listen();
        }
        if (!watched)
        {
            if (drawing > 0) camera!.enabled = false;
            drawing = 0;
            return;
        }
        if (thing == null || !UnityEngine.Object.IsNativeObjectAlive(thing)) MakeCamera();
        Fly(passed);
        // Drawn in one frame only, and read two later: then it is ready, and the game needn't wait for it.
        if (drawing > 0)
        {
            camera!.enabled = false;
            if (++drawing < 4) return;
            drawing = 0;
            Send();
        }
        else if (now - drawn > Interval && writing.IsCompleted)
        {
            drawn = now;
            drawing = 1;
            camera!.enabled = true;
        }
    }

    // What it costs the game, in the log.
    static void Tell()
    {
        told = now;
        if (pictures > 0)
            Log.Info(string.Create(CultureInfo.InvariantCulture, $"free camera: {pictures} pictures, each {reading / pictures:0.0} ms to read and {packing / pictures:0.0} to pack; a frame takes {watchedTime / Math.Max(1, watchedFrames):0.0} ms watched ({watchedFrames}), {otherTime / Math.Max(1, otherFrames):0.0} not ({otherFrames})"));
        (reading, packing, watchedTime, otherTime) = (0, 0, 0, 0);
        (pictures, watchedFrames, otherFrames) = (0, 0, 0);
    }

    static void Listen()
    {
        if (!File.Exists(input)) return;
        string text;
        try { text = File.ReadAllText(input); }
        catch (IOException) { return; }   // the window is writing it
        string[] p = text.Split(' ');
        if (p.Length != 9 || p[8] != ";" || !int.TryParse(p[0], out int n) || n == count) return;
        if (count < 0) (turned, tilted) = (Number(p[4]), Number(p[5]));
        count = n;
        heard = now;
        move = new Vector3(Number(p[1]), Number(p[2]), Number(p[3]));
        yaw += Number(p[4]) - turned;
        pitch = Math.Clamp(pitch + Number(p[5]) - tilted, -89, 89);
        (turned, tilted) = (Number(p[4]), Number(p[5]));
        follow = p[6] == "1";
        if (int.Parse(p[7]) == resets) return;
        resets = int.Parse(p[7]);
        placed = false;
    }

    static float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    static void Fly(float passed)
    {
        if (GamePlayer.Head is { } head && (!placed || follow))
        {
            // Behind the player and a little above, looking the way they do.
            if (!placed)
            {
                Vector3 facing = head.forward;
                yaw = MathF.Atan2(facing.x, facing.z) * 180 / MathF.PI;
                pitch = 15;
            }
            placed = true;
            at = head.position - Forward() * 2;
        }
        float y = yaw * MathF.PI / 180;
        at += (new Vector3(MathF.Cos(y), 0, -MathF.Sin(y)) * move.x + new Vector3(0, move.y, 0) + Forward() * move.z) * passed;
        float half = y / 2, tilt = pitch * MathF.PI / 360;
        UnityEngine.Transform t = thing!.transform!;
        t.position = at;
        t.rotation = new Quaternion(MathF.Cos(half) * MathF.Sin(tilt), MathF.Sin(half) * MathF.Cos(tilt), -MathF.Sin(half) * MathF.Sin(tilt), MathF.Cos(half) * MathF.Cos(tilt));
    }

    static Vector3 Forward()
    {
        float y = yaw * MathF.PI / 180, p = pitch * MathF.PI / 180;
        return new Vector3(MathF.Sin(y) * MathF.Cos(p), -MathF.Sin(p), MathF.Cos(y) * MathF.Cos(p));
    }

    // It goes with its scene, so there is a new one in each; the textures stay.
    static void MakeCamera()
    {
        if (target == null)
        {
            nint rt = GcHandle.KeepForever(UnityEngine.RenderTexture.GameClass.New());
            int w = Width, h = Height, depth = 24, format = (int)UnityEngine.TextureFormat.RGBA32;
            bool mips = false;
            UnityEngine.RenderTexture.GameClass.Method(".ctor", "System.Int32", "System.Int32", "System.Int32").Invoke(rt, Arg.Of(&w), Arg.Of(&h), Arg.Of(&depth));
            target = new UnityEngine.RenderTexture(rt);
            target.hideFlags = UnityEngine.HideFlags.HideAndDontSave;
            nint tex = GcHandle.KeepForever(UnityEngine.Texture2D.GameClass.New());
            UnityEngine.Texture2D.GameClass.Method(".ctor", "System.Int32", "System.Int32", "UnityEngine.TextureFormat", "System.Boolean")
                .Invoke(tex, Arg.Of(&w), Arg.Of(&h), Arg.Of(&format), Arg.Of(&mips));
            copy = new UnityEngine.Texture2D(tex);
            copy.hideFlags = UnityEngine.HideFlags.HideAndDontSave;
        }
        nint raw = GcHandle.KeepForever(UnityEngine.GameObject.GameClass.New());
        UnityEngine.GameObject.GameClass.Method(".ctor", "System.String").Invoke(raw, Il2Cpp.String("TestFreecam"));
        thing = new UnityEngine.GameObject(raw);
        camera = new UnityEngine.Camera(GcHandle.KeepForever(thing.AddComponent(UnityEngine.Camera.GameClass.TypeObject)!));
        camera.enabled = false;
        camera.fieldOfView = 60;
        camera.nearClipPlane = 0.03f;
        camera.stereoTargetEye = UnityEngine.StereoTargetEyeMask.None;
        camera.targetTexture = target;
        placed = false;
        drawing = 0;
        Log.Info("free camera made");
    }

    static void Send()
    {
        long start = Stopwatch.GetTimestamp();
        UnityEngine.RenderTexture? before = UnityEngine.RenderTexture.active;
        UnityEngine.RenderTexture.active = target;
        copy!.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
        UnityEngine.RenderTexture.active = before;
        reading += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        start = Stopwatch.GetTimestamp();
        nint jpg = UnityEngine.ImageConversion.EncodeToJPG(copy, Quality)!.Ptr;
        int size = (int)Il2Cpp.ArrayLength(jpg);
        packing += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        pictures++;
        byte[] bytes = new byte[size + 8];
        new ReadOnlySpan<byte>(Il2Cpp.ArrayData<byte>(jpg), size).CopyTo(bytes);
        BitConverter.TryWriteBytes(bytes.AsSpan(size), ++number);
        "CAM!"u8.CopyTo(bytes.AsSpan(size + 4));
        string file = ModData.Combine($"testfreecam-{number % Slots}.jpg");
        if (number == 1) Log.Info($"free camera: first picture, {size} bytes");
        // The window may be reading that one; the next picture comes soon.
        writing = Task.Run(() => { try { File.WriteAllBytes(file, bytes); } catch (IOException) { } });
    }
}
