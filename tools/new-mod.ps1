# Makes a new C# mod with a vendo app, ready to build and change.
# Usage: .\new-mod.ps1 "My Mod" [-Id mymod] [-App MYMOD] [-Author you] [-Description "..."]
# Writes csharp\<id>\. The id also names the .so and must be unique among installed mods.

param(
    [Parameter(Mandatory)] [string]$Name,
    [string]$Id,
    [string]$App,
    [string]$Author = (git config user.name),
    [string]$Description
)

$ErrorActionPreference = 'Stop'
if (-not $Id) { $Id = ($Name -replace '[^A-Za-z0-9]', '').ToLowerInvariant() }
if ($Id -cnotmatch '^[a-z][a-z0-9]*$') { throw "The id must be small letters and digits, starting with a letter: '$Id'. Pass one with -Id." }
if (-not $App) { $App = $Id.ToUpperInvariant() }
if ($App -notmatch '^[A-Za-z0-9 -]+$') { throw "The app's name may have letters, digits, spaces and dashes: '$App'" }
if (-not $Description) { $Description = "Adds a $App app to the vendo." }
if (-not $Author) { $Author = 'unknown' }

$dir = Join-Path $PSScriptRoot "..\csharp\$Id"
if (Test-Path $dir) { throw "csharp\$Id is already there" }

# MyMod from "My mod"; the id's letters if the name has nothing usable.
$class = -join ($Name -split '[^A-Za-z0-9]+' | Where-Object { $_ } | ForEach-Object { $_.Substring(0, 1).ToUpperInvariant() + $_.Substring(1) })
if ($class -notmatch '^[A-Za-z]') { $class = $Id.Substring(0, 1).ToUpperInvariant() + $Id.Substring(1) }

$modClass = if ($class -cmatch 'Mod$') { $class } else { "$($class)Mod" }

$files = @{}
$files["$class.csproj"] = @'
<Project Sdk="Microsoft.NET.Sdk">

  <!-- Id and version are in mod.json; build with build.ps1. -->
  <PropertyGroup>
    <RootNamespace>@CLASS@</RootNamespace>
    <H3ModClass>@CLASS@.@MODCLASS@</H3ModClass>
    <H3ModTag>@CLASS@</H3ModTag>
  </PropertyGroup>

  <Import Project="..\H3Lib\H3Lib.targets" />

</Project>
'@
$files['build.ps1'] = @'
# Builds build\@ID@.qmod. Usage: .\build.ps1 [-Ndk <path to NDK>]
param([string]$Ndk = $env:ANDROID_NDK_HOME)
& "$PSScriptRoot\..\H3Lib\build-mod.ps1" -ModDir $PSScriptRoot -Ndk $Ndk
'@
$files["src\$modClass.cs"] = @'
using H3Lib;
using H3Lib.Unity;

namespace @CLASS@;

public sealed class @MODCLASS@ : Mod
{
    protected override void OnLoad() => VendoApp.Register<@CLASS@App>();
}

// Settings are saved in <ModData>/@CFG@.cfg.
// For a launcher picture, add icons/@APP@.png (512 x 128, white on transparent).
public sealed class @CLASS@App : VendoApp
{
    int _pressed;

    public @CLASS@App() : base("@APP@", new Color(0.20f, 0.55f, 0.35f)) { }

    protected override void Build(VendoPage page)
    {
        page.Title("@APP@");
        VendoText status = page.Text("Not pressed yet.");
        page.Button("Press me", () =>
        {
            status.Text = $"Pressed {++_pressed} times.";
            Log.Info($"pressed {_pressed} times, switch is {Settings.GetBool("switch", false)}");
        });
        VendoGroup grid = page.Grid();
        grid.Toggle("A switch", "switch", false);
        grid.Slider("A number", 0, 10, "number", 5, whole: true);
    }
}
'@

$files['mod.json'] = @'
{
  "_QPVersion": "1.2.0",
  "name": @NAME@,
  "id": "@ID@",
  "author": @AUTHOR@,
  "version": "0.1.0",
  "packageId": "com.rustltd.h3vr2",
  "packageVersion": "20261210B",
  "modloader": "Scotland2",
  "description": @DESCRIPTION@,
  "modFiles": [
    "lib@ID@.so"
  ],
  "lateModFiles": [],
  "libraryFiles": [],
  "dependencies": [],
  "fileCopies": []
}
'@
# With their quotes, and anything inside escaped.
$files['mod.json'] = $files['mod.json'].Replace('@NAME@', ($Name | ConvertTo-Json)).Replace('@AUTHOR@', ($Author | ConvertTo-Json)).Replace('@DESCRIPTION@', ($Description | ConvertTo-Json))

New-Item -ItemType Directory "$dir\src" | Out-Null
$dir = (Resolve-Path $dir).Path
foreach ($file in $files.Keys) {
    $text = $files[$file].Replace('@CLASS@', $class).Replace('@MODCLASS@', $modClass).Replace('@ID@', $Id).Replace('@APP@', $App).Replace('@CFG@', $App.ToLowerInvariant())
    [IO.File]::WriteAllText("$dir\$file", $text.Replace("`r`n", "`n") + "`n")
}

"Made csharp\$Id. Build it with csharp\$Id\build.ps1, then install csharp\$Id\build\$Id.qmod."
