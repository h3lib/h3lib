# Your first mod

In this guide you make a mod with its own app on the vendo, put it in the game, and change it. You need to know a little C#.

## 1. What you need

- Windows, and H3VR2 on the PC through Venture.
- The [.NET 10 SDK](https://dotnet.microsoft.com/download).
- The [Android NDK](https://developer.android.com/ndk/downloads), r30. Unzip it anywhere, for example to `D:\Android\android-ndk-r30`.
- A mod manager: [Holster](https://github.com/h3lib/holster) or H3VR2 Mod Manager (the one for `.qmod` files, not the Quest app of that name). Use it to put a mod loader into the game first; every mod
  needs one.
- `h3lib.qmod` from the [releases](https://github.com/h3lib/h3lib/releases). All mods share it.
- This repo:

```powershell
git clone https://github.com/h3lib/h3lib.git
cd h3lib
```

If PowerShell says that running scripts is disabled, allow it for this window: `Set-ExecutionPolicy -Scope Process Bypass`.

## 2. Make it and build it

```powershell
.\tools\new-mod.ps1 "My Mod"
.\csharp\mymod\build.ps1 -Ndk D:\Android\android-ndk-r30
```

The first line makes the folder `csharp\mymod`. The second builds `csharp\mymod\build\mymod.qmod`, the file you install and share. It is small, as
everything it uses is in H3Lib.

## 3. Try it

1. Close the game and install `h3lib.qmod` and `mymod.qmod` with your mod manager. Holster may say that the mod is for another game version; see
   [below](#it-doesnt-work).
2. Start the game, go to the hub and walk up to the vendo, the machine with the screen.
3. Open the new app, MYMOD, and press **Give me a gun**. An AK-74 appears in front of you.

## 4. What is in it

| | |
|---|---|
| `mod.json` | The mod's name, id, version and description |
| `src\MyMod.cs` | Your code |
| `MyMod.csproj`, `build.ps1` | For building; you can leave them as they are |

There are two classes in the code. `MyMod` starts with the game. Its `OnLoad` runs while the game is still loading, so it only says what should
happen later. `MyModApp` is the app, and its `Build` puts things on the page, from the top down.

## 5. Add a button

In `Build`, below the button that is there:

```csharp
page.Button("Fill my gun", () =>
{
    if (GameGuns.Held(ControllerHand.Right) is { } gun) status.Text = $"Rounds loaded: {GameGuns.FillUp(gun)}.";
    else status.Text = "Hold a gun in your right hand.";
});
```

`status` is the text the page already has. Build again, install the new `.qmod` over the old one, and start the game:

![The app on the vendo, with both buttons, a switch and a slider](images/first-mod.png)

## 6. React to the game

In `OnLoad`, below the line with `VendoApp.Register`:

```csharp
int dead = 0;
GameSosigs.WhenDies(_ => GameMessage.Show("Sosig down", $"That makes {++dead}."));
```

Now every dead Sosig gives a message. There are more of these: `GameGuns.WhenFired`, `GamePlayer.WhenHurt`, `Controls.WhenPressed` and so on.

## 7. Go on

- [Recipes](guide/recipes.md): short pieces of code for common things, to copy.
- [Functions](functions.md): everything H3Lib can do.
- [The library in detail](../csharp/H3Lib/README.md): settings, more pages, sounds, 3D models, hooks.
- [TESTR](../csharp/testr) shows every control an app can have.

## Share it

Set the `version`, `author` and `description` in its `mod.json` and build it once more. Whoever plays with it needs `h3lib.qmod` too, of the same
version as yours or newer: send them to the [releases](https://github.com/h3lib/h3lib/releases).

## It doesn't work

- **Look in the log.** On a PC it is `%LOCALAPPDATA%\Venture\logs\runtime-com.rustltd.h3vr2.log`. Your mod's lines have `[MyMod]` in them,
  errors too. Write your own with `Log.Info("got here")`.
- **The app isn't there.** Look at the board right of the stairs in the hub: its page Mods lists what is installed and what didn't start, and why.
  No page Mods? Then H3Lib isn't running. Is the mod switched on in your mod manager, and does the game have a mod loader? Two mods can't have an app of the
  same name.
- **Holster says it is for another version.** A new mod's `mod.json` has `"packageVersion": "20261210B"`. Change it to your game's version.
- **The page Mods says that your mod needs a newer H3Lib.** Your copy of this repo is newer than your `h3lib.qmod`. Get the newest one, or build it:
  `.\csharp\h3lib-mod\build.ps1`, which writes `csharp\h3lib-mod\build\h3lib.qmod`.
- **It doesn't build.** Read the first error; later ones often come from it. If the NDK or .NET isn't found, give the path: `-Ndk` for
  `build.ps1`, and `-Dotnet` for `csharp\H3Lib\build-mod.ps1`.
- **Something is null.** While a scene loads there is no player. See the top of the [recipes](guide/recipes.md).

Stuck? [Open an issue](https://github.com/h3lib/h3lib/issues) with your game version and the log.
