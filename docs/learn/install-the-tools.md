# Install the tools

Get your PC ready to build mods. You do this once.

## What you need

- Windows 10 or 11
- About 5 GB of free space
- H3VR2 on this PC through [Venture](put-it-in-the-game.md#venture) or [RETUBED](https://github.com/TimBuckrue/RETUBED)

## 1. .NET 10

.NET turns your code into a program.

1. Open the [.NET download page](https://dotnet.microsoft.com/download).
2. Get the **.NET 10 SDK** for Windows x64. Not the "Runtime".
3. Run the installer.

## 2. Android NDK

The game is a Quest game. The NDK makes the file a Quest game can load.

1. Open the [NDK download page](https://developer.android.com/ndk/downloads).
2. Get **r30** for Windows. It is a zip.
3. Unzip it to `D:\Android`. Any folder without spaces will do.

You now have a folder such as `D:\Android\android-ndk-r30`.

## 3. H3Lib's folder

1. Open [H3Lib on GitHub](https://github.com/h3lib/h3lib).
2. Press **Code** and then **Download ZIP**.
3. Unzip it. This guide uses `D:\h3lib`.

You know Git? Then clone it instead:

```powershell
git clone https://github.com/h3lib/h3lib.git D:\h3lib
```

## 4. An editor

Notepad works. [Visual Studio Code](https://code.visualstudio.com/) is nicer. It is free.

## 5. Tell Windows where the NDK is

1. Press the Windows key.
2. Type `PowerShell` and press Enter.
3. Paste this with your own folder and press Enter:

```powershell
setx ANDROID_NDK_HOME D:\Android\android-ndk-r30
```

4. Close PowerShell and open it again.

## Check it worked

Type this in the new PowerShell window:

```powershell
dotnet --version
Test-Path $env:ANDROID_NDK_HOME
```

You should see a number that starts with `10.` and then `True`.

## If it did not work

| You see | Do this |
|---|---|
| `dotnet` is not recognized | Install the .NET SDK again. Then open a new PowerShell window |
| A number that starts with 9 or lower | You have an older .NET. Install 10 next to it |
| `False` | The folder in step 5 is wrong. It must have a folder `toolchains` in it |
| `Cannot bind argument` | Open a new PowerShell window. The old one doesn't know the NDK yet |

## Next

[Make your first mod](first-mod.md)
