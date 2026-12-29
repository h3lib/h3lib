# Builds build\h3lib.qmod, the mod that holds .NET and H3Lib for all others.   .\build.ps1 [-Ndk <path>] [-Dotnet <dotnet.exe>]
# The first time it downloads .NET for Android from nuget.org, 25 MB.
# -LibraryOnly: just H3Lib.dll, which mods are built against (H3Lib\build-mod.ps1 -Shared does this itself).
param([string]$Ndk = $env:ANDROID_NDK_HOME, [string]$Dotnet = 'D:\dotnet\dotnet.exe', [switch]$LibraryOnly)
$ErrorActionPreference = 'Stop'
if (-not $Ndk) { $Ndk = 'D:\Android\android-ndk-r30' }
if (-not (Test-Path $Dotnet) -and ($found = Get-Command dotnet.exe -ErrorAction SilentlyContinue)) { $Dotnet = $found.Source }
$env:DOTNET_ROOT = Split-Path $Dotnet; $env:DOTNET_NOLOGO = '1'; $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$version = (Get-Content "$PSScriptRoot\mod.json" -Raw | ConvertFrom-Json).version
foreach ($f in 'H3Lib.csproj', '..\H3Lib\src\Mod.cs') {
    if (-not (Select-String -Path "$PSScriptRoot\$f" -Pattern $version -SimpleMatch -Quiet)) { throw "$f has another version than mod.json, $version" }
}
& $Dotnet build "$PSScriptRoot\H3Lib.csproj" -c Release -v q "-p:H3Runtime=$(-not $LibraryOnly)"
if ($LASTEXITCODE) { throw 'H3Lib did not build' }
if ($LibraryOnly) { return }

$clang = "$Ndk\toolchains\llvm\prebuilt\windows-x86_64\bin\clang.exe"
if (-not (Test-Path $clang)) { throw 'Android NDK not found. Pass -Ndk <path> or set ANDROID_NDK_HOME.' }
$with = (& $Dotnet msbuild "$PSScriptRoot\H3Lib.csproj" -getProperty:NuGetPackageRoot -getProperty:H3RuntimeVersion | ConvertFrom-Json).Properties
$pack = Join-Path $with.NuGetPackageRoot "microsoft.netcore.app.runtime.linux-bionic-arm64\$($with.H3RuntimeVersion)\runtimes\linux-bionic-arm64"
if (-not (Test-Path $pack)) { throw ".NET for Android isn't there: $pack" }
$out = "$PSScriptRoot\build"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory "$out\files", "$out\stage" | Out-Null
& $clang --target=aarch64-linux-android29 -shared -fPIC -O2 -funwind-tables -s -o "$out\files\liboriginal.so" "$PSScriptRoot\native\original.c"
if ($LASTEXITCODE) { throw 'original.c did not compile' }
Copy-Item "$pack\lib\net10.0\*.dll", "$pack\native\System.Private.CoreLib.dll", "$pack\native\libcoreclr.so", "$pack\native\libSystem.Native.so", `
    "$PSScriptRoot\bin\Release\net10.0\H3Lib.dll" "$out\files"

# Condiment has a Mono of its own in the game and lets everyone see its functions. Ours has the same names, and would call that one's.
# DF_SYMBOLIC in the list of flags makes Android look in the library itself first.
$so = [IO.File]::ReadAllBytes("$out\files\libcoreclr.so"); $marked = $false
for ($i = 0; $i -lt [BitConverter]::ToUInt16($so, 56); $i++) {
    $head = [int][BitConverter]::ToInt64($so, 32) + 56 * $i
    if ([BitConverter]::ToUInt32($so, $head) -ne 2) { continue }
    for ($at = [int][BitConverter]::ToInt64($so, $head + 8); ($tag = [BitConverter]::ToInt64($so, $at)) -ne 0; $at += 16) {
        if ($tag -eq 30) { $so[$at + 8] = $so[$at + 8] -bor 2; $marked = $true }
    }
}
if (-not $marked) { throw 'libcoreclr.so has no flags to change' }
[IO.File]::WriteAllBytes("$out\files\libcoreclr.so", $so)
# And its own library gets a name of its own, inside too, as a loaded one is found by its name: see our_library in host.c.
$latin = [Text.Encoding]::GetEncoding(28591); $text = $latin.GetString([IO.File]::ReadAllBytes("$out\files\libSystem.Native.so"))
if (-not $text.Contains("`0libSystem.Native.so`0")) { throw 'libSystem.Native.so has another name inside' }
[IO.File]::WriteAllBytes("$out\files\libH3Libs.Native.so", $latin.GetBytes($text.Replace("`0libSystem.Native.so`0", "`0libH3Libs.Native.so`0")))
Remove-Item "$out\files\libSystem.Native.so"

$stream = [IO.File]::Create("$out\pack.bin")
foreach ($f in Get-ChildItem "$out\files" | Sort-Object Name) {
    $head = New-Object byte[] 64
    $name = [Text.Encoding]::ASCII.GetBytes($f.Name)
    if ($name.Length -gt 55) { throw "the name is too long: $($f.Name)" }
    $name.CopyTo($head, 0); [BitConverter]::GetBytes([long]$f.Length).CopyTo($head, 56)
    $data = [IO.File]::ReadAllBytes($f.FullName)
    $stream.Write($head, 0, 64); $stream.Write($data, 0, $data.Length)
    $stream.Write((New-Object byte[] 16), 0, (16 - $data.Length % 16) % 16)
}
$stream.Close()
$hash = (Get-FileHash "$out\pack.bin").Hash
Push-Location $out
try {
    & $clang --target=aarch64-linux-android29 -shared -fPIC -O2 -std=c17 -Wall -Wextra -Werror -fvisibility=hidden -s '-Wl,--no-undefined' '-Wl,-z,max-page-size=16384' `
        '-DPACK=\"pack.bin\"' "-DBUILD=\`"$hash\`"" "-DVERSION=\`"$version\`"" -o "$out\stage\libh3lib.so" "$PSScriptRoot\native\host.c" -llog -ldl
    if ($LASTEXITCODE) { throw 'host.c did not compile' }
}
finally { Pop-Location }
Copy-Item "$PSScriptRoot\mod.json" "$out\stage"
Compress-Archive "$out\stage\*" "$out\h3lib.zip"
Move-Item "$out\h3lib.zip" "$out\h3lib.qmod"
"Built $out\h3lib.qmod, {0:0.0} MB, installed {1:0.0} MB" -f ((Get-Item "$out\h3lib.qmod").Length / 1MB), ((Get-Item "$out\stage\libh3lib.so").Length / 1MB)
