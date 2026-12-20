# Builds the C# mod with NativeAOT into an arm64 Android .so and packs it with mod.json into
# build\<id>.qmod. Cross-OS from Windows: ILC compiles the C#, the NDK's clang/lld links.
# Usage: .\build.ps1 [-Ndk <path to NDK>] [-Dotnet <dotnet.exe>]

param(
    [string]$Ndk = $env:ANDROID_NDK_HOME,
    [string]$Dotnet = 'D:\dotnet\dotnet.exe'
)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

if (-not $Ndk -or -not (Test-Path $Ndk)) { throw "Android NDK not found. Pass -Ndk <path> or set ANDROID_NDK_HOME." }
if (-not (Test-Path $Dotnet)) { throw ".NET SDK not found at $Dotnet. Pass -Dotnet <path to dotnet.exe>." }
$bin = Join-Path $Ndk 'toolchains\llvm\prebuilt\windows-x86_64\bin'

$env:PATH = "$bin;$env:PATH"   # NativeAOT looks for 'clang' and 'llvm-objcopy' on PATH
$env:DOTNET_ROOT = Split-Path $Dotnet
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

# Shims for libc functions Venture's emulated libc lacks (see native\venture_shim.c).
New-Item -ItemType Directory -Force obj | Out-Null
& (Join-Path $bin 'clang.exe') --target=aarch64-linux-android29 -O2 -fPIC -fvisibility=hidden -c native\venture_shim.c -o obj\venture_shim.o
if ($LASTEXITCODE -ne 0) { throw "shim compile failed" }

& $Dotnet publish -c Release
if ($LASTEXITCODE -ne 0) { throw "publish failed" }

$mod = Get-Content mod.json -Raw | ConvertFrom-Json
$so = $mod.modFiles[0]
New-Item -ItemType Directory -Force build | Out-Null
Copy-Item "bin\Release\net10.0\linux-bionic-arm64\publish\$so" "build\$so" -Force
& (Join-Path $bin 'llvm-strip.exe') --strip-unneeded "build\$so"

$stage = 'build\stage'
Remove-Item -Recurse -Force $stage -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $stage | Out-Null
Copy-Item mod.json, "build\$so" $stage

$qmod = "build\$($mod.id).qmod"
Remove-Item -Force $qmod, "$qmod.zip" -ErrorAction SilentlyContinue
Compress-Archive -Path "$stage\*" -DestinationPath "$qmod.zip"
Move-Item "$qmod.zip" $qmod

Write-Host "Built $qmod"
