using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using H3Game.FMOD.Studio;
using H3Game.FMODUnity;
using H3Game.Footlong;
using H3Game.UnityEngine;
using H3Game.UnityEngine.SceneManagement;
using H3Lib.Unity;

namespace H3Lib;

// Plays your own sound files (.wav, .ogg, .mp3) through the game's sound engine, FMOD, and the game's
// own sounds.
//
//   GameSound beep = GameSound.Load(ModData.Combine("Mods/mymod/beep.wav"));   // from OnLoad too
//   beep.Play(0.5f);                                 // in both ears, wherever the player is
//   beep.PlayAt(position);                           // from a place in the world
//   PlayingSound hum = beep.PlayOn(gun, loop: true); // from a thing, wherever it goes
//   hum.Pitch = 1.5f;
//   hum.Stop();
//
//   GameSound bang = GameSound.BuiltIn("bang.wav");  // sounds/bang.wav in the mod's folder
//
//   GameSound.PlayGameSound("event:/...", position); // GameSound.GameSounds lists the names
//   GameSound.WhenGameSoundStarts(s => { if (s.Name == "event:/...") { s.Silence(); beep.PlayAt(s.Position); } });
//
// Your own sounds don't follow the game's volume settings (multiply by GameVolume for that), go through walls and go on while the game is
// paused; the game's own do as they do in the game. On Unity's thread only.
public sealed unsafe class GameSound
{
    // FMOD's names for these begin with FMOD_: LOOP_OFF, LOOP_NORMAL, 2D, 3D, CREATESAMPLE, 3D_INVERSETAPEREDROLLOFF.
    const uint LoopOff = 0x1, LoopOn = 0x2, TwoD = 0x8, ThreeD = 0x10, CreateSample = 0x100, FadeByDistance = 0x800000;

    static nint system, studio;
    static delegate* unmanaged<nint, byte*, uint, nint, nint*, int> createSound;
    static delegate* unmanaged<nint, nint, nint, int, nint*, int> playSound;
    internal static delegate* unmanaged<nint, float, int> setVolume, setPitch, setDoppler;
    internal static delegate* unmanaged<nint, float*, int> getVolume, getPitch, getAudibility;
    internal static delegate* unmanaged<nint, int, int> setPaused;
    internal static delegate* unmanaged<nint, int*, int> isPlaying, getPaused;
    internal static delegate* unmanaged<nint, Vector3*, Vector3*, int> setPosition, getPosition;   // and speed
    internal static delegate* unmanaged<nint, int> stop;
    static delegate* unmanaged<nint, uint, int> setMode;
    static delegate* unmanaged<nint, float, float, int> setDistances;
    static delegate* unmanaged<nint, int, Vector3*, Vector3*, Vector3*, Vector3*, int> getListener;

    nint _sound;
    Func<nint>? _later;
    PlayingSound? _last;

    GameSound(Func<nint> load)
    {
        if (Ready) _sound = load();
        else _later = load;
    }

    // Loads the whole file into memory. Throws if FMOD can't. In OnLoad the game's sound engine isn't there
    // yet: then FMOD gets it as it is first played, and that throws.
    public static GameSound Load(string path)
    {
        if (Ready) return new GameSound(() => Open(path));
        byte[] file = File.ReadAllBytes(path);   // it may be gone by then
        return new GameSound(() => Open(file, path));
    }

    static bool Ready
    {
        get
        {
            if (system != 0) return true;
            if (Engine("libfmod.so") == 0) return false;
            Init();
            return true;
        }
    }

    static nint Open(string path)
    {
        Init();
        nint sound = 0;
        fixed (byte* name = Native.Utf8Z(path)) Check(createSound(system, name, TwoD | CreateSample, 0, &sound), "loading " + path);
        return sound;
    }

    // From the mod's sounds folder: BuiltIn("beep.wav") is sounds/beep.wav. Throws if there is none.
    public static GameSound BuiltIn(string name)
    {
        Assembly mod = ModIdentity.Current.Assembly;
        return FromBytes(ModelFiles.BuiltIn("sounds/" + name, mod) ?? throw new FileNotFoundException($"no {name} in the mod's sounds folder"), name);
    }

    // What is in a .wav, .ogg or .mp3 file. name is for errors.
    public static GameSound FromBytes(byte[] file, string name = "sound") => new(() => Open(file, name));

    static nint Open(byte[] file, string name)
    {
        // FMOD reads it from disk, all at once.
        string path = Path.Combine(Application.temporaryCachePath!, $"h3lib-{Guid.NewGuid():N}");
        try
        {
            File.WriteAllBytes(path, file);
            return Open(path);
        }
        catch (IOException e)
        {
            throw new IOException($"{name}: {e.Message}", e);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // How loud the player has the game's sound effects, 0 to 1. Your own sounds follow it if you multiply by it:
    // beep.Play(0.5f * GameSound.GameVolume). 1 while the game has no sound yet.
    public static float GameVolume
    {
        get
        {
            if (H3Game.Audio.I is not { } audio) return 1;
            float effects = 1, all = 1;
            if (audio._vcaSoundEffects.getVolume(ref effects) != 0) effects = 1;
            if (audio._busMaster.getVolume(ref all) != 0) all = 1;
            return System.Math.Clamp(effects * all, 0, 1);
        }
    }

    // In both ears. volume: 0 to 1. pitch: 2 is twice as fast and an octave higher.
    public PlayingSound Play(float volume = 1, float pitch = 1, bool loop = false) => Begin(volume, pitch, loop, null, 0, 0, null);

    // From a place in the world. Up to near metres away it is at full volume; it fades to nothing at far.
    // It ends when the scene changes.
    public PlayingSound PlayAt(Vector3 position, float volume = 1, float pitch = 1, bool loop = false, float near = 1, float far = 50) =>
        Begin(volume, pitch, loop, position, near, far, null);

    // The same, following a thing. When that is destroyed a loop stops, and any other sound ends where it was.
    public PlayingSound PlayOn(Component thing, float volume = 1, float pitch = 1, bool loop = false, float near = 1, float far = 50) =>
        Begin(volume, pitch, loop, thing.transform!.position, near, far, thing.transform);
    public PlayingSound PlayOn(GameObject thing, float volume = 1, float pitch = 1, bool loop = false, float near = 1, float far = 50) =>
        Begin(volume, pitch, loop, thing.transform!.position, near, far, thing.transform);

    PlayingSound Begin(float volume, float pitch, bool loop, Vector3? position, float near, float far, Transform? on)
    {
        if (position != null && !(near > 0 && far > near)) throw new ArgumentException($"near {near} must be over 0 and far {far} over near");
        if (_later != null)
        {
            _sound = _later();
            _later = null;
        }
        nint channel = 0;
        Check(playSound(system, _sound, 0, 1, &channel), "playing a sound");   // paused, until all is set
        try
        {
            Check(setMode(channel, (loop ? LoopOn : LoopOff) | (position == null ? TwoD : ThreeD | FadeByDistance)), "setting how a sound plays");
            Check(setVolume(channel, volume), "setting the volume");
            Check(setPitch(channel, pitch), "setting the pitch");
            if (position is Vector3 at)
            {
                Vector3 still = default;
                Check(setDistances(channel, near, far), "setting how far a sound is heard");
                Check(setDoppler(channel, 0), "setting a sound's doppler effect");   // walking would change the pitch
                Check(setPosition(channel, &at, &still), "placing a sound");
            }
            Check(setPaused(channel, 0), "starting a sound");
        }
        catch
        {
            stop(channel);
            throw;
        }
        _last = new OwnSound(channel, loop, on);
        if (position != null) PlayingSound.Watch(_last);
        return _last;
    }

    // Whether the last one you started still plays.
    public bool IsPlaying => _last?.IsPlaying ?? false;

    // Where the sound engine has the player's ears: position, the way they face, and up.
    internal static (Vector3 Position, Vector3 Forward, Vector3 Up) Ears
    {
        get
        {
            Init();
            Vector3 at, speed, forward, up;
            Check(getListener(system, 0, &at, &speed, &forward, &up), "asking for the player's ears");
            return (at, forward, up);
        }
    }

    // --- the game's own sounds ---------------------------------------------------------------------

    // One of GameSounds by name, or what a wrapper gives you, such as atm.errorSound. The game treats it like
    // its own: volume settings, walls, echo, pausing. How far it is heard is up to the sound.
    public static PlayingSound PlayGameSound(string name, Vector3 position) => PlayGameSound(FindGameSound(name), position);
    public static PlayingSound PlayGameSound(string name, Component on) => PlayGameSound(FindGameSound(name), on);
    public static PlayingSound PlayGameSound(EventReference sound, Vector3 position) => BeginGameSound(sound, position, null);
    public static PlayingSound PlayGameSound(EventReference sound, Component on) => BeginGameSound(sound, on.transform!.position, on.transform);

    static PlayingSound BeginGameSound(EventReference sound, Vector3 position, Transform? on)
    {
        if (sound.IsNull) throw new ArgumentException("this game sound is empty");
        H3Game.Audio audio = H3Game.Audio.I ?? throw new InvalidOperationException("the game has no sound yet");
        var how = new SoundParams(SoundParams.GameClass.New());
        SoundParams.GameClass.Method(".ctor").Invoke(how);
        how.WorldPos = position;
        if (on != null) how.Transform = on;
        how.SkipDistanceDelay = true;   // else one far away starts later, as sound takes time
        nint playing = audio.PlaySound(sound, how);
        if (playing == 0) throw new InvalidOperationException("the game doesn't play this sound");
        var made = new OfGame(new H3Game.Audio_PlayingSound(playing), on != null);
        PlayingSound.Watch(made);
        return made;
    }

    // The names of all that are loaded now.
    public static List<string> GameSounds
    {
        get
        {
            var names = new List<string>();
            foreach (nint bank in ListOf(Studio(), "FMOD_Studio_System_GetBankCount", "FMOD_Studio_System_GetBankList"))
                foreach (nint sound in ListOf(bank, "FMOD_Studio_Bank_GetEventCount", "FMOD_Studio_Bank_GetEventList"))
                    if (NameOf(sound) is string name) names.Add(name);
            return names.Distinct().Order(StringComparer.Ordinal).ToList();
        }
    }

    public static EventReference FindGameSound(string name)
    {
        EventReference found = default;
        var lookup = (delegate* unmanaged<nint, byte*, EventReference*, int>)StudioFunction("FMOD_Studio_System_LookupID");
        int result;
        fixed (byte* n = Native.Utf8Z(name)) result = lookup(Studio(), n, &found);
        return result == 0 ? found : throw new ArgumentException($"no game sound '{name}' (FMOD error {result}); GameSound.GameSounds lists them");
    }

    static nint Studio()
    {
        if (studio == 0) studio = Il2Cpp.Unbox<nint>(Il2CppClass.Find("FMODUnity", "RuntimeManager").Method("get_StudioSystem").Invoke(0));
        return studio != 0 ? studio : throw new InvalidOperationException("the game's sound engine has not started");
    }

    static nint StudioFunction(string name) => Function("libfmodstudio.so", name);

    static nint[] ListOf(nint owner, string countName, string listName)
    {
        int count = 0, got = 0;
        Check(((delegate* unmanaged<nint, int*, int>)StudioFunction(countName))(owner, &count), "counting game sounds");
        if (count == 0) return [];
        var all = new nint[count];
        fixed (nint* a = all) Check(((delegate* unmanaged<nint, nint*, int, int*, int>)StudioFunction(listName))(owner, a, count, &got), "listing game sounds");
        return all[..got];
    }

    static string? NameOf(nint sound)
    {
        var get = (delegate* unmanaged<nint, byte*, int, int*, int>)StudioFunction("FMOD_Studio_EventDescription_GetPath");
        byte* name = stackalloc byte[512];
        int size = 0;   // with the 0 at the end
        return get(sound, name, 512, &size) == 0 && size > 1 ? Encoding.UTF8.GetString(name, size - 1) : null;
    }

    static readonly object adding = new();
    static Action<StartingSound>[] starts = [];
    static bool listening;
    static readonly Dictionary<nint, string> names = new();   // by FMOD's description of the sound

    // Each time the game starts one of its sounds, before it is heard; also those of PlayGameSound, so don't play
    // the same one from here. From anywhere, OnLoad included. There can be many in a frame: be quick.
    public static GameListener WhenGameSoundStarts(Action<StartingSound> action)
    {
        lock (adding)
        {
            starts = [.. starts, action];
            if (!listening)
            {
                listening = true;
                // Virtual, so all are caught; the ones that override it each need their own.
                Hook.After(SoundParams.Methods.Apply, (SoundParams how, EventInstance sound) => Started(how, sound));
                Hook.After(SoundParamsGunshot.Methods.Apply, (SoundParamsGunshot how, EventInstance sound) => Started(how, sound));
                Hook.After(SoundParamsObjectImpact.Methods.Apply, (SoundParamsObjectImpact how, EventInstance sound) => Started(how, sound));
                Hook.After(SoundParamsProjectileImpact.Methods.Apply, (SoundParamsProjectileImpact how, EventInstance sound) => Started(how, sound));
            }
        }
        return new GameListener { Undo = () => { lock (adding) starts = GameLoop.Without(starts, action); } };
    }

    static void Started(SoundParams how, EventInstance sound)
    {
        Action<StartingSound>[] all = starts;
        if (all.Length == 0) return;
        nint kind = 0;
        if (((delegate* unmanaged<nint, nint*, int>)(description != 0 ? description : description = StudioFunction("FMOD_Studio_EventInstance_GetDescription")))(sound.handle, &kind) != 0) return;
        if (!names.TryGetValue(kind, out string? name)) names[kind] = name = NameOf(kind) ?? "";
        var started = new StartingSound(name, how, sound);
        foreach (Action<StartingSound> action in all)
        {
            try
            {
                action(started);
            }
            catch (Exception e)
            {
                Log.Error("when a game sound started", e);
            }
        }
    }

    static nint description;

    // Writes a .wav of one tone, for beeps.
    public static void WriteTone(string path, float hertz, float seconds)
    {
        const int Rate = 48000;
        int count = (int)(seconds * Rate);
        using var file = new BinaryWriter(File.Create(path));
        file.Write("RIFF"u8); file.Write(36 + count * 2); file.Write("WAVEfmt "u8);
        file.Write(16); file.Write((short)1); file.Write((short)1); file.Write(Rate); file.Write(Rate * 2); file.Write((short)2); file.Write((short)16);
        file.Write("data"u8); file.Write(count * 2);
        for (int i = 0; i < count; i++)
        {
            // Fades over 5 ms at both ends; a sudden start or stop clicks.
            float fade = System.Math.Min(1, System.Math.Min(i, count - 1 - i) / (0.005f * Rate));
            file.Write((short)(MathF.Sin(2 * MathF.PI * hertz * i / Rate) * fade * 0.8f * short.MaxValue));
        }
    }

    static void Init()
    {
        if (system != 0) return;
        nint F(string name) => Function("libfmod.so", "FMOD5_" + name);
        createSound = (delegate* unmanaged<nint, byte*, uint, nint, nint*, int>)F("System_CreateSound");
        playSound = (delegate* unmanaged<nint, nint, nint, int, nint*, int>)F("System_PlaySound");
        setVolume = (delegate* unmanaged<nint, float, int>)F("Channel_SetVolume");
        setPaused = (delegate* unmanaged<nint, int, int>)F("Channel_SetPaused");
        isPlaying = (delegate* unmanaged<nint, int*, int>)F("Channel_IsPlaying");
        getPaused = (delegate* unmanaged<nint, int*, int>)F("Channel_GetPaused");
        getVolume = (delegate* unmanaged<nint, float*, int>)F("Channel_GetVolume");
        setPitch = (delegate* unmanaged<nint, float, int>)F("Channel_SetPitch");
        getPitch = (delegate* unmanaged<nint, float*, int>)F("Channel_GetPitch");
        setDoppler = (delegate* unmanaged<nint, float, int>)F("Channel_Set3DDopplerLevel");
        getAudibility = (delegate* unmanaged<nint, float*, int>)F("Channel_GetAudibility");
        setPosition = (delegate* unmanaged<nint, Vector3*, Vector3*, int>)F("Channel_Set3DAttributes");
        getPosition = (delegate* unmanaged<nint, Vector3*, Vector3*, int>)F("Channel_Get3DAttributes");
        setDistances = (delegate* unmanaged<nint, float, float, int>)F("Channel_Set3DMinMaxDistance");
        setMode = (delegate* unmanaged<nint, uint, int>)F("Channel_SetMode");
        stop = (delegate* unmanaged<nint, int>)F("Channel_Stop");
        getListener = (delegate* unmanaged<nint, int, Vector3*, Vector3*, Vector3*, Vector3*, int>)F("System_Get3DListenerAttributes");
        // FMOD.System is a struct that only holds the native pointer.
        nint boxed = Il2CppClass.Find("FMODUnity", "RuntimeManager").Method("get_CoreSystem").Invoke(0);
        system = Il2Cpp.Unbox<nint>(boxed);
        if (system == 0) throw new InvalidOperationException("the game's sound engine has not started");
    }

    // 0 if the game hasn't loaded it. On PC both are in one.
    static nint Engine(string library) =>
        MonoLayer.Active ? MonoLayer.Library("fmodstudio.dll") : Native.Open(library, Native.RTLD_NOW | Native.RTLD_NOLOAD);

    static nint Function(string library, string name)
    {
        nint lib = Engine(library);
        if (lib == 0) throw new InvalidOperationException("the game's sound engine is not loaded");
        nint p = !MonoLayer.Active ? Native.Sym(lib, name) : System.Runtime.InteropServices.NativeLibrary.TryGetExport(lib, name, out nint found) ? found : 0;
        return p != 0 ? p : throw new InvalidOperationException("no " + name);
    }

    static void Check(int result, string what)
    {
        if (result != 0) throw new IOException($"{what}: FMOD error {result}");
    }
}

// One of the game's own that is about to be heard, see GameSound.WhenGameSoundStarts. Only for use right there.
public sealed class StartingSound
{
    readonly EventInstance _sound;

    internal StartingSound(string name, SoundParams how, EventInstance sound) => (Name, Params, _sound) = (name, how, sound);

    public string Name { get; }          // as in GameSound.GameSounds
    public SoundParams Params { get; }   // a SoundParamsGunshot for a shot

    // The thing it is on, if any.
    public Transform? On => Params.Transform is { m_CachedPtr: not 0 } on ? on : null;
    public Vector3 Position => On?.position ?? Params.WorldPos;

    // Nobody hears it. For the game it still plays, so Sosigs do notice it.
    public void Silence() => _sound.setVolume(0);
}

// A sound that was started. Changing one that has ended does nothing.
public abstract class PlayingSound
{
    public abstract bool IsPlaying { get; }   // also while paused
    public abstract float Volume { get; set; }
    public abstract float Pitch { get; set; }
    public abstract bool Paused { get; set; }

    // Where it is heard from. Setting it makes a sound that follows a thing stay there.
    public abstract Vector3 Position { get; set; }

    public abstract void Stop();

    // --- every frame -------------------------------------------------------------------------------

    // The ones with a place in the world.
    static readonly List<PlayingSound> watched = new();
    static bool watching;
    Scene _scene;

    internal static void Watch(PlayingSound sound)
    {
        sound._scene = SceneManager.GetActiveScene();
        watched.Add(sound);
        if (watching) return;
        watching = true;
        GameLoop.EveryFrame(Look);
    }

    static void Look()
    {
        if (watched.Count == 0) return;
        Scene now = SceneManager.GetActiveScene();
        foreach (PlayingSound sound in watched.ToArray())   // a copy: a listener of the game's can start another
        {
            try
            {
                if (sound.IsPlaying && !GameTask.SameScene(sound._scene, now)) sound.Stop();
                if (sound.IsPlaying)
                {
                    sound.Follow();
                    continue;
                }
            }
            catch (Exception e)
            {
                Log.Error("following a sound", e);
            }
            watched.Remove(sound);
            sound.Forget();
        }
    }

    internal abstract void Follow();
    internal abstract void Forget();
}

// From a file: a channel of FMOD's. When it ends FMOD uses the channel again, and says that this one isn't valid.
sealed unsafe class OwnSound : PlayingSound
{
    readonly nint _channel;
    readonly bool _loop;
    GcHandle? _on;

    internal OwnSound(nint channel, bool loop, Transform? on)
    {
        _channel = channel;
        _loop = loop;
        // Not a weak one: the game drops its object for a Transform when nobody uses it, and makes another later.
        if (on != null) _on = new GcHandle(on);
    }

    public override bool IsPlaying
    {
        get
        {
            int playing = 0;
            return GameSound.isPlaying(_channel, &playing) == 0 && playing != 0;
        }
    }

    public override float Volume
    {
        get { float v = 0; GameSound.getVolume(_channel, &v); return v; }
        set => GameSound.setVolume(_channel, value);
    }

    public override float Pitch
    {
        get { float v = 0; GameSound.getPitch(_channel, &v); return v; }
        set => GameSound.setPitch(_channel, value);
    }

    public override bool Paused
    {
        get { int v = 0; GameSound.getPaused(_channel, &v); return v != 0; }
        set => GameSound.setPaused(_channel, value ? 1 : 0);
    }

    public override Vector3 Position
    {
        get { Vector3 at = default, speed; GameSound.getPosition(_channel, &at, &speed); return at; }
        set
        {
            Forget();
            Place(value);
        }
    }

    // How loud it is for the player, distance included.
    internal float Audibility
    {
        get { float v = 0; GameSound.getAudibility(_channel, &v); return v; }
    }

    public override void Stop() => GameSound.stop(_channel);

    void Place(Vector3 at)
    {
        Vector3 still = default;
        GameSound.setPosition(_channel, &at, &still);
    }

    internal override void Follow()
    {
        if (_on == null) return;
        Transform? on = Transform.From(_on.Target);
        if (on != null && on.m_CachedPtr != 0)   // that is 0 once Unity has destroyed it
        {
            Place(on.position);
            return;
        }
        Forget();
        if (_loop) Stop();
    }

    internal override void Forget()
    {
        _on?.Dispose();
        _on = null;
    }
}

// One of the game's own, which the game looks after.
sealed class OfGame : PlayingSound
{
    readonly H3Game.Audio_PlayingSound _sound;
    readonly bool _follows;
    GcHandle? _keep;
    float _volume = 1, _pitch = 1;
    bool _paused;

    internal OfGame(H3Game.Audio_PlayingSound sound, bool follows)
    {
        _sound = sound;
        _follows = follows;
        _keep = new GcHandle(sound);
    }

    internal H3Game.Audio_PlayingSound Game => _sound;

    // It is kept until the frame after it ended; then the game may have thrown it away.
    public override bool IsPlaying => _keep != null && _sound.State != H3Game.SoundState.Finished;

    public override float Volume
    {
        get => _volume;
        set { _volume = value; Apply(); }
    }

    public override float Pitch
    {
        get => _pitch;
        set { _pitch = value; Apply(); }
    }

    public override bool Paused
    {
        get => _paused;
        set
        {
            _paused = value;
            if (IsPlaying) _sound.SetPaused(value);
        }
    }

    public override Vector3 Position
    {
        get
        {
            if (!IsPlaying) return default;
            SoundParams how = _sound.Params!;
            Transform? on = how.Transform;
            return on != null && on.m_CachedPtr != 0 ? on.position : how.WorldPos;
        }
        set
        {
            if (!IsPlaying) return;
            SoundParams how = _sound.Params!;
            how.WorldPos = value;
            how.Transform = null;
        }
    }

    public override void Stop()
    {
        if (IsPlaying) _sound.Stop();
    }

    // The event isn't there yet while the game holds the sound back; Follow then does it.
    bool _applied = true;

    void Apply()
    {
        if (!IsPlaying) return;
        var playing = _sound.FmodEventInstance;
        _applied = playing.handle != 0 && playing.setVolume(_volume) == 0 && playing.setPitch(_pitch) == 0;
    }

    internal override void Follow()
    {
        if (!_applied) Apply();
        // What it is on can be destroyed; the game's own code expects it to be there.
        if (!_follows) return;
        SoundParams how = _sound.Params!;
        Transform? on = how.Transform;
        if (on == null) return;
        if (on.m_CachedPtr != 0) how.WorldPos = on.position;
        else how.Transform = null;
    }

    internal override void Forget()
    {
        _keep?.Dispose();
        _keep = null;
    }
}
