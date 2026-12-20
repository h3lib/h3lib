# Compiles h3lib on its own into build\libh3lib.a, to check it builds. Mods don't link this archive:
# build-mod.ps1 compiles the sources into each mod.
# Usage: .\build.ps1 [-Ndk <path to NDK>]

param([string]$Ndk = $env:ANDROID_NDK_HOME)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

if (-not $Ndk -or -not (Test-Path $Ndk)) {
    throw "Android NDK not found. Pass -Ndk <path> or set ANDROID_NDK_HOME."
}
$bin = Join-Path $Ndk 'toolchains\llvm\prebuilt\windows-x86_64\bin'
$clang = Join-Path $bin 'clang++.exe'

New-Item -ItemType Directory -Force build | Out-Null
$objects = @()
foreach ($src in Get-ChildItem src -Filter *.cpp) {
    $obj = "build\$($src.BaseName).o"
    & $clang --target=aarch64-linux-android29 -std=c++20 -O2 -fPIC -fvisibility=hidden -Wall -Wextra -Werror `
        -I include -c $src.FullName -o $obj
    if ($LASTEXITCODE -ne 0) { throw "compile failed: $($src.Name)" }
    $objects += $obj
}
Remove-Item -Force build\libh3lib.a -ErrorAction SilentlyContinue
& (Join-Path $bin 'llvm-ar.exe') rcs build\libh3lib.a @objects
if ($LASTEXITCODE -ne 0) { throw "ar failed" }
Write-Host "Built build\libh3lib.a"
