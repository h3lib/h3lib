# Builds this test mod with h3lib compiled in: build\<id>.qmod.
param([string]$Ndk = $env:ANDROID_NDK_HOME)
& (Join-Path $PSScriptRoot '..\..\h3lib\build-mod.ps1') -ModDir $PSScriptRoot -Ndk $Ndk
