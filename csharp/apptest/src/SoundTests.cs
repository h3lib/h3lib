using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.FMODUnity;
using H3Game.Footlong;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// GameSound at places in the world, on a thing, and the game's own sounds. All quiet and short.
static class SoundTests
{
    static GameSound? early;

    // From OnLoad, where the sound engine isn't there yet.
    public static void OnLoad() => early = GameSound.BuiltIn("ding.wav");

    public static void Run(Action<string, bool> check)
    {
        check("a sound that was loaded in OnLoad plays", early?.Play(0.1f).IsPlaying == true);
        string path = ModData.Combine("apptest-tone.wav");
        GameSound.WriteTone(path, 440, 0.4f);
        GameSound tone = GameSound.Load(path);
        File.Delete(path);
        Vector3 head = Player.I!.Head!.position;
        (Vector3 ears, Vector3 forward, Vector3 up) = GameSound.Ears;
        Log.Info($"ears {ears}, facing {forward}, up {up}; head {head}, facing {Player.I.Head.forward}");
        check($"the ears are {(ears - head).magnitude:0.00} m from the head", (ears - head).magnitude < 0.5f);

        PlayingSound both = tone.Play(0.1f, 2);
        check($"in both ears: volume {both.Volume:0.00}, pitch {both.Pitch:0.00}", both.IsPlaying && tone.IsPlaying && Near(both.Volume, 0.1f) && Near(both.Pitch, 2));

        // A loop, as the first run of the code below can take longer than the tone.
        var close = (OwnSound)tone.PlayAt(head + new Vector3(0, 0, 0.5f), 0.1f, loop: true);
        PlayingSound ends = tone.PlayAt(head + new Vector3(0, 0, 0.5f), 0.1f);
        var middle = (OwnSound)tone.PlayAt(head + new Vector3(0, 0, 10), 0.1f, loop: true);
        var away = (OwnSound)tone.PlayAt(head + new Vector3(0, 0, 60), 0.1f, loop: true);
        PlayingSound still = tone.PlayAt(head, 0.1f);
        still.Paused = true;

        UnityEngine.GameObject thing = Empty("AppTestSound");
        thing.transform!.position = head + Vector3.right;
        PlayingSound hum = tone.PlayOn(thing, 0.05f, loop: true), once = tone.PlayOn(thing, 0.05f, pitch: 0.1f);   // takes 4 s of real time; at 2 s it had ended before the check in a slow run (486)
        check($"on a thing at {thing.transform.position}: {hum.Position}", Near(hum.Position, thing.transform.position));

        GameLoop.After(0.25f, () =>
        {
            check($"loudness at 0.5 m {close.Audibility:0.0000}, 10 m {middle.Audibility:0.0000}, 60 m {away.Audibility:0.0000}",
                close.Audibility > middle.Audibility && middle.Audibility > away.Audibility && away.Audibility < 0.001f && close.Audibility > 0.05f);
            thing.transform.position = head - Vector3.right;
        });
        GameLoop.After(0.8f, () =>
        {
            check("ended by themselves, but not the loops or the paused one", !both.IsPlaying && !ends.IsPlaying && close.IsPlaying && middle.IsPlaying && away.IsPlaying && still.IsPlaying && still.Paused);
            both.Volume = 1;
            both.Stop();
            check($"follows to {thing.transform.position}: {hum.Position}", Near(hum.Position, thing.transform.position) && Near(once.Position, hum.Position));
            middle.Position = head;
            middle.Pitch = 0.5f;
            check($"moved to {middle.Position}, pitch {middle.Pitch:0.00}", Near(middle.Position, head) && Near(middle.Pitch, 0.5f));
            close.Stop();
            away.Stop();
            still.Stop();
            check("stopped", !close.IsPlaying && !away.IsPlaying && !still.IsPlaying && middle.IsPlaying);
            UnityEngine.Object.Destroy(thing);
        });
        GameLoop.After(1.2f, () =>
        {
            check($"its thing is gone: the loop stops {!hum.IsPlaying}, the other goes on {once.IsPlaying}", !hum.IsPlaying && once.IsPlaying);
            middle.Stop();
            once.Stop();
        });

        GamesOwn(check, head);
        GameLoop.After(4, () => Starting(check, head));
    }

    // The game's sounds as they start, one of them silenced, a sound in the mod, and the player's volume.
    static void Starting(Action<string, bool> check, Vector3 head)
    {
        GameSound ding = GameSound.BuiltIn("ding.wav");
        PlayingSound own = ding.Play(0.1f * GameSound.GameVolume);
        check("a sound from the mod's sounds folder plays", own.IsPlaying);
        bool threw = false;
        try { GameSound.BuiltIn("no.wav"); }
        catch (FileNotFoundException) { threw = true; }
        check("a sound that isn't in the mod", threw);
        threw = false;
        try { GameSound.FromBytes([1, 2, 3], "nonsense"); }
        catch (IOException e) { threw = e.Message.StartsWith("nonsense"); }
        check("bytes that are no sound", threw);
        check("nothing is left in the cache folder", Directory.GetFiles(UnityEngine.Application.temporaryCachePath!, "h3lib-*").Length == 0);

        var audio = H3Game.Audio.I!;
        float before = 1;
        audio._vcaSoundEffects.getVolume(ref before);
        float volume = GameSound.GameVolume;
        audio._vcaSoundEffects.setVolume(before / 2);
        float half = GameSound.GameVolume;
        audio._vcaSoundEffects.setVolume(before);
        check($"the player's volume {volume:0.00}, effects turned down to half {half:0.00}", volume > 0 && Near(half, volume / 2) && Near(GameSound.GameVolume, volume));

        // The same sound twice: heard, and silenced.
        string name = GameSound.GameSounds.First(n => n.Contains("click", StringComparison.OrdinalIgnoreCase));
        int heard = 0;
        Vector3 at = default;
        bool silence = false;
        GameListener listener = GameSound.WhenGameSoundStarts(s =>
        {
            if (s.Name != name) return;
            heard++;
            at = s.Position;
            if (silence) s.Silence();
        });
        GameListener fails = GameSound.WhenGameSoundStarts(_ => throw new InvalidOperationException("on purpose, when a sound starts"));
        Vector3 place = head + Vector3.forward;
        var loud = (OfGame)GameSound.PlayGameSound(name, place);
        // The click is over in a moment, so its volume is read as early as the silenced one's.
        GameLoop.After(0.05f, () =>
        {
            float a = VolumeOf(loud);
            check($"{name} started {heard} time, at {at}", heard == 1 && Near(at, place));
            fails.Stop();
            silence = true;
            var quiet = (OfGame)GameSound.PlayGameSound(name, place);
            GameLoop.After(0.05f, () =>
            {
                float b = VolumeOf(quiet);
                check($"its volume {a:0.00}, and silenced {b:0.00}", heard == 2 && a > 0 && b == 0);
                listener.Stop();
                GameSound.PlayGameSound(name, place);
                GameLoop.After(0.1f, () => check($"stopped listening: still {heard}", heard == 2));
            });
        });
    }

    // -1 when it has ended.
    static float VolumeOf(OfGame sound)
    {
        float volume = -1;
        if (sound.IsPlaying) sound.Game.FmodEventInstance.getVolume(ref volume);
        return volume;
    }

    static void GamesOwn(Action<string, bool> check, Vector3 head)
    {
        List<string> names = GameSound.GameSounds;
        Log.Info($"{names.Count} game sounds, one in ten: {string.Join(", ", names.Where((_, i) => i % 10 == 0))}");
        check("the game's sounds have names", names.Count > 100 && names.Any(n => n.StartsWith("event:/")));
        bool threw = false;
        try
        {
            GameSound.FindGameSound("event:/no/such");
        }
        catch (ArgumentException e)
        {
            Log.Info($"as it should: {e.Message}");
            threw = true;
        }
        check("no such game sound", threw);

        // Short ones, as far as a name can tell.
        string? name = names.Find(n => n.Contains("click", StringComparison.OrdinalIgnoreCase)) ?? names.Find(n => n.StartsWith("event:/"));
        if (name == null) return;
        EventReference sound = GameSound.FindGameSound(name);
        var played = (OfGame)GameSound.PlayGameSound(name, head + Vector3.forward);
        Describe($"{name} right away", played);
        played.Volume = 0.5f;
        check($"plays {name}", played.IsPlaying && played.Game.FmodEventReference.Guid.Data1 == sound.Guid.Data1);
        GameLoop.After(0.05f, () => Describe("after 0.05 s", played));
        GameLoop.After(3, () =>
        {
            Describe("after 3 s", played);
            played.Stop();
        });
        GameLoop.After(3.5f, () => check("over by now", !played.IsPlaying));

        UnityEngine.GameObject thing = Empty("AppTestGameSound");
        thing.transform!.position = head + Vector3.right;
        var on = (OfGame)GameSound.PlayGameSound(sound, thing.transform);
        check($"on a thing: {on.Position}", Near(on.Position, thing.transform.position));
        UnityEngine.Object.Destroy(thing);   // the game must survive that
        GameLoop.After(0.5f, () => Describe("its thing was destroyed", on));
        GameLoop.After(2, on.Stop);
    }

    // What the game makes of it: whether the FMOD event is there at once, and takes our volume and place.
    static void Describe(string when, OfGame sound)
    {
        if (!sound.IsPlaying)
        {
            Log.Info($"{when}: ended");
            return;
        }
        var playing = sound.Game.FmodEventInstance;
        float volume = -1, pitch = -1;
        int result = playing.handle == 0 ? -1 : playing.getVolume(ref volume);
        if (playing.handle != 0) playing.getPitch(ref pitch);
        Log.Info($"{when}: {sound.Game.State}, held back {sound.Game.DeferredTimer:0.000} s, event {playing.handle:x}, result {result}, volume {volume:0.00}, pitch {pitch:0.00}, at {sound.Position}, takes {sound.Game.GetDuration():0.00} s");
    }

    static UnityEngine.GameObject Empty(string name)
    {
        nint made = UnityEngine.GameObject.GameClass.New();
        UnityEngine.GameObject.GameClass.Method(".ctor", "System.String").Invoke(made, Il2Cpp.String(name));
        return new UnityEngine.GameObject(made);
    }

    static bool Near(float a, float b) => MathF.Abs(a - b) < 0.01f;
    static bool Near(Vector3 a, Vector3 b) => (a - b).magnitude < 0.05f;
}
