# Builds a C# H3Lib mod with NativeAOT into an arm64 Android .so and packs it with mod.json into
# <mod>\build\<id>.qmod. Cross-OS from Windows: ILC compiles the C#, the NDK's clang/lld links.
# The id and version come from the mod's mod.json; its modFiles must be ["lib<id>.so"].
# Usage: .\build-mod.ps1 -ModDir <mod folder> [-Ndk <path to NDK>] [-Dotnet <dotnet.exe>] [-Shared [-Out build]]
# -Shared makes <mod>\build\shared\<id>.qmod instead: a small mod that uses the one H3Lib in the game (csharp\h3lib-mod). New mods are
# of this kind, and have it in build with -Out.

param(
    [Parameter(Mandatory)] [string]$ModDir,
    [string]$Ndk = $env:ANDROID_NDK_HOME,
    [string]$Dotnet = 'D:\dotnet\dotnet.exe',
    [switch]$Shared,
    [string]$Out = 'build\shared'
)

$ErrorActionPreference = 'Stop'
if (-not $Ndk) { $Ndk = 'D:\Android\android-ndk-r30' }
if (-not (Test-Path $Ndk)) { throw "Android NDK not found. Pass -Ndk <path> or set ANDROID_NDK_HOME." }
if (-not (Test-Path $Dotnet) -and ($found = Get-Command dotnet.exe -ErrorAction SilentlyContinue)) { $Dotnet = $found.Source }
if (-not (Test-Path $Dotnet)) { throw ".NET SDK not found at $Dotnet. Pass -Dotnet <path to dotnet.exe>." }
$bin = Join-Path $Ndk 'toolchains\llvm\prebuilt\windows-x86_64\bin'
$lib = $PSScriptRoot
$ModDir = (Resolve-Path $ModDir).Path

$mod = Get-Content (Join-Path $ModDir 'mod.json') -Raw | ConvertFrom-Json
$so = "lib$($mod.id).so"
if ($mod.modFiles.Count -ne 1 -or $mod.modFiles[0] -ne $so) { throw "mod.json modFiles must be [`"$so`"]" }

$env:PATH = "$bin;$env:PATH"   # NativeAOT looks for 'clang' and 'llvm-objcopy' on PATH
$env:DOTNET_ROOT = Split-Path $Dotnet
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

if ($Shared) {
    if (-not ($Out -match '^build(\\|$)')) { throw "-Out must be build or a folder in it: it is emptied first" }
    & "$lib\..\h3lib-mod\build.ps1" -Ndk $Ndk -Dotnet $Dotnet -LibraryOnly
    $out = Join-Path $ModDir $Out
    Remove-Item -Recurse -Force $out -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force "$out\stage" | Out-Null
    $project = @(Get-ChildItem $ModDir -Filter *.csproj)[0].FullName
    & $Dotnet build $project -c Release -v q "-p:H3Shared=true;H3ModId=$($mod.id);H3ModVersion=$($mod.version);BaseIntermediateOutputPath=obj\shared\;BaseOutputPath=bin\shared\"
    if ($LASTEXITCODE -ne 0) { throw "the mod did not build" }
    Copy-Item "$ModDir\bin\shared\Release\net10.0\lib$($mod.id).dll" "$out\mod.dll"

    # Names with quotes and the like go to the compiler in a file.
    $name = $mod.name -replace '[\\"]', '' -replace '[^\x20-\x7e]', '?'
    Set-Content "$out\mod.h" "#define MOD_ID `"$($mod.id)`"`n#define MOD_VERSION `"$($mod.version)`"`n#define MOD_NAME `"$name`"`n#define MOD_DLL `"mod.dll`"" -Encoding ascii
    Push-Location $out
    try {
        & (Join-Path $bin 'clang.exe') --target=aarch64-linux-android29 -shared -fPIC -Os -std=c17 -Wall -Wextra -Werror -fvisibility=hidden -s '-Wl,--no-undefined' `
            '-Wl,-z,max-page-size=16384' "-Wl,-soname,$so" -include mod.h -o "stage\$so" "$lib\..\h3lib-mod\native\stub.c" -llog
        if ($LASTEXITCODE -ne 0) { throw "stub.c didn't compile" }
    }
    finally { Pop-Location }

    # A mod manager can then say that H3Lib is missing.
    $h3lib = (Get-Content "$lib\..\h3lib-mod\mod.json" -Raw | ConvertFrom-Json).version
    $mod.dependencies = @($mod.dependencies | Where-Object { $_ -and $_.id -ne 'h3lib' }) + [pscustomobject]@{ id = 'h3lib'; version = ">=$h3lib" }
    [IO.File]::WriteAllText("$out\stage\mod.json", ($mod | ConvertTo-Json -Depth 5))
    Copy-Item "$out\stage\$so" $out   # tools\test-run.ps1 takes it from here
    Compress-Archive "$out\stage\*" "$out\$($mod.id).zip"
    Move-Item "$out\$($mod.id).zip" "$out\$($mod.id).qmod"
    Write-Host "Built $out\$($mod.id).qmod"
    return
}

# Shims for libc functions Venture's emulated libc lacks (see native\venture_shim.c).
New-Item -ItemType Directory -Force (Join-Path $lib 'obj') | Out-Null
foreach ($c in 'venture_shim', 'original') {
    & (Join-Path $bin 'clang.exe') --target=aarch64-linux-android29 -O2 -fPIC -fvisibility=hidden -funwind-tables `
        -c (Join-Path $lib "native\$c.c") -o (Join-Path $lib "obj\$c.o")
    if ($LASTEXITCODE -ne 0) { throw "$c.c didn't compile" }
}

Push-Location $ModDir
try {
    & $Dotnet publish -c Release -p:H3ModId=$($mod.id) -p:H3ModVersion=$($mod.version)
    if ($LASTEXITCODE -ne 0) { throw "publish failed" }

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
    Write-Host "Built $ModDir\$qmod"
}
finally {
    Pop-Location
}
