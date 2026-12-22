using System;
using System.IO;

namespace H3Lib;

// Plays your own sound files (.wav, .ogg, .mp3) through the game's sound engine, FMOD. The sound is
// heard in both ears, not from a place in the world, and doesn't follow the game's volume settings.
//
//   GameSound beep = GameSound.Load(ModData.Combine("Mods/mymod/beep.wav"));   // once the game runs
//   beep.Play(0.5f);
public sealed unsafe class GameSound
{
    const uint TwoD = 0x8, CreateSample = 0x100;

    static nint system;
    static delegate* unmanaged<nint, byte*, uint, nint, nint*, int> createSound;
    static delegate* unmanaged<nint, nint, nint, int, nint*, int> playSound;
    static delegate* unmanaged<nint, float, int> setVolume;
    static delegate* unmanaged<nint, int, int> setPaused;
    static delegate* unmanaged<nint, int*, int> isPlaying;

    readonly nint _sound;
    nint _channel;

    GameSound(nint sound) => _sound = sound;

    // Loads the whole file into memory. Throws if FMOD can't.
    public static GameSound Load(string path)
    {
        Init();
        nint sound = 0;
        fixed (byte* name = Native.Utf8Z(path)) Check(createSound(system, name, TwoD | CreateSample, 0, &sound), "loading " + path);
        return new GameSound(sound);
    }

    // volume: 0 to 1.
    public void Play(float volume = 1)
    {
        nint channel = 0;
        Check(playSound(system, _sound, 0, 1, &channel), "playing a sound");   // paused, until the volume is set
        Check(setVolume(channel, volume), "setting the volume");
        Check(setPaused(channel, 0), "starting a sound");
        _channel = channel;
    }

    public bool IsPlaying
    {
        get
        {
            int playing = 0;
            // FMOD reuses channels, and then says that this one is no longer valid.
            return _channel != 0 && isPlaying(_channel, &playing) == 0 && playing != 0;
        }
    }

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
            float fade = Math.Min(1, Math.Min(i, count - 1 - i) / (0.005f * Rate));
            file.Write((short)(MathF.Sin(2 * MathF.PI * hertz * i / Rate) * fade * 0.8f * short.MaxValue));
        }
    }

    static void Init()
    {
        if (system != 0) return;
        nint lib = Native.Open("libfmod.so", Native.RTLD_NOW | Native.RTLD_NOLOAD);
        if (lib == 0) throw new InvalidOperationException("the game's sound engine is not loaded");
        nint F(string name)
        {
            nint p = Native.Sym(lib, name);
            return p != 0 ? p : throw new InvalidOperationException("no " + name);
        }
        createSound = (delegate* unmanaged<nint, byte*, uint, nint, nint*, int>)F("FMOD5_System_CreateSound");
        playSound = (delegate* unmanaged<nint, nint, nint, int, nint*, int>)F("FMOD5_System_PlaySound");
        setVolume = (delegate* unmanaged<nint, float, int>)F("FMOD5_Channel_SetVolume");
        setPaused = (delegate* unmanaged<nint, int, int>)F("FMOD5_Channel_SetPaused");
        isPlaying = (delegate* unmanaged<nint, int*, int>)F("FMOD5_Channel_IsPlaying");
        // FMOD.System is a struct that only holds the native pointer.
        nint boxed = Il2CppClass.Find("FMODUnity", "RuntimeManager").Method("get_CoreSystem").Invoke(0);
        system = Il2Cpp.Unbox<nint>(boxed);
        if (system == 0) throw new InvalidOperationException("the game's sound engine has not started");
    }

    static void Check(int result, string what)
    {
        if (result != 0) throw new IOException($"{what}: FMOD error {result}");
    }
}
