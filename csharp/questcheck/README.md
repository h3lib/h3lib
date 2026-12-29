# Quest check

Does the .NET of the mod [H3Lib](../h3lib-mod/README.md) run on a real Quest? A small app that finds out without touching the game. It starts
.NET with the same `host.c` as the mod, for the same Android versions as the game, and checks:

- opening libraries that were copied into the app's own folder, as a mod loader does;
- compiling code while running, and its speed; exceptions, null references, tasks, new code;
- most of `H3Lib.dll`, loaded from memory as mods are, and compiled but not run;
- threads that are stopped with signals 30 and 24, as the game's garbage collector does, while they call C# and .NET collects.

It can't tell whether .NET gets on with the game itself, nor whether the game starts with mods on a headset.

```powershell
.\csharp\h3lib-mod\build.ps1
.\csharp\questcheck\build.ps1      # build\questcheck.apk, signed with a key that it makes in build\key
```

## Tested

2026-12-27, in Venture without the game (`build.ps1 -Venture`, `venture.sh`): 0 failed, four times. .NET started in 0.2 s, 1335 methods of H3Lib
compiled in 2.5 s, and about 2550 stops during 600,000 calls into C# did no harm. Without `our_sigaction` in `host.c` it crashed within a second,
so the check does see that problem. Venture runs only the library, not the window or the `.apk`.

2026-12-29, **on a real Quest 3** (Android 14, Horizon OS 210), started over USB with the headset asleep: 0 failed, four times. .NET started in 0.1 s,
1535 methods of H3Lib compiled in about 2 s, and in the last three runs about 11,500 stops and 1,480 collections during 600,000 calls into C# did no harm.
Nobody looked at the window. This is without the game: H3Lib in the game on a Quest is **not tried**.

## On the headset (Quest 3 or 3S, as the game needs)

1. Turn on developer mode in the Meta Horizon app on the phone, connect the Quest by USB and allow USB debugging in the headset.
2. `adb install build\questcheck.apk`
3. `adb shell am start -n org.h3lib.questcheck/android.app.NativeActivity`, or open "H3Lib check" among the apps from unknown sources.
4. The window is yellow for about 15 seconds, then **green** if all is well or **red** if a check failed. If it closes, .NET crashed.
5. `adb shell cat /sdcard/Android/data/org.h3lib.questcheck/files/report.txt`, and `adb logcat -d` if it closed.
6. `adb uninstall org.h3lib.questcheck` takes it away again.
