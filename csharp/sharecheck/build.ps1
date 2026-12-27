# Builds build\shared\sharecheck.qmod. Usage: .\build.ps1 [-Ndk <path to NDK>]
param([string]$Ndk = $env:ANDROID_NDK_HOME)
& "$PSScriptRoot\..\H3Lib\build-mod.ps1" -ModDir $PSScriptRoot -Ndk $Ndk -Shared
