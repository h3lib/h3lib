# Builds a mod with h3lib compiled in, and packs it with mod.json into <mod>\build\<id>.qmod.
# Each mod's build.ps1 calls this. Usage: build-mod.ps1 -ModDir <mod folder> [-Ndk <path to NDK>]

param(
    [Parameter(Mandatory = $true)][string]$ModDir,
    [string]$Ndk = $env:ANDROID_NDK_HOME
)

$ErrorActionPreference = 'Stop'
$lib = $PSScriptRoot
$ModDir = (Resolve-Path $ModDir).Path

if (-not $Ndk -or -not (Test-Path $Ndk)) {
    throw "Android NDK not found. Pass -Ndk <path> or set ANDROID_NDK_HOME."
}
$bin = Join-Path $Ndk 'toolchains\llvm\prebuilt\windows-x86_64\bin'
$clang = Join-Path $bin 'clang++.exe'
if (-not (Test-Path $clang)) { throw "clang++ not found at $clang" }

$mod = Get-Content (Join-Path $ModDir 'mod.json') -Raw | ConvertFrom-Json
$so = $mod.modFiles[0]
$build = Join-Path $ModDir 'build'
New-Item -ItemType Directory -Force $build | Out-Null

$sources = @(Get-ChildItem (Join-Path $ModDir 'src') -Filter *.cpp | ForEach-Object FullName) +
           @(Get-ChildItem (Join-Path $lib 'src') -Filter *.cpp | ForEach-Object FullName)

# arm64 Android, API 29 (Quest). libc++ is linked statically so the .so has no extra runtime
# dependency; -fvisibility=hidden and --exclude-libs keep only setup/load/late_load exported, so two
# mods with their own copy of h3lib never see each other's symbols.
& $clang --target=aarch64-linux-android29 `
    -std=c++20 -O2 -fPIC -shared -fvisibility=hidden -Wall -Wextra `
    -I (Join-Path $lib 'include') `
    -static-libstdc++ '-Wl,--no-undefined' '-Wl,--exclude-libs,ALL' "-Wl,-soname,$so" `
    @sources -o (Join-Path $build $so) -llog -ldl
if ($LASTEXITCODE -ne 0) { throw "compile failed" }

& (Join-Path $bin 'llvm-strip.exe') --strip-unneeded (Join-Path $build $so)

$stage = Join-Path $build 'stage'
Remove-Item -Recurse -Force $stage -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $stage | Out-Null
Copy-Item (Join-Path $ModDir 'mod.json'), (Join-Path $build $so) $stage

$qmod = Join-Path $build "$($mod.id).qmod"
Remove-Item -Force $qmod, "$qmod.zip" -ErrorAction SilentlyContinue
Compress-Archive -Path "$stage\*" -DestinationPath "$qmod.zip"
Move-Item "$qmod.zip" $qmod

Write-Host "Built $qmod"
