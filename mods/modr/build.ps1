# Builds this mod with h3lib compiled in: build\<id>.qmod.
# Usage: .\build.ps1 [-Ndk <path to NDK>]   (or set ANDROID_NDK_HOME)

param([string]$Ndk = $env:ANDROID_NDK_HOME)

& (Join-Path $PSScriptRoot '..\..\h3lib\build-mod.ps1') -ModDir $PSScriptRoot -Ndk $Ndk
