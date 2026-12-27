# Builds build\questcheck.apk: does the .NET of the mod H3Lib run on a real Quest?   .\build.ps1 [-Ndk <path>] [-Dotnet <dotnet.exe>]
# -Venture: build\venture\libquestcheck.so instead, for: venture-runtime.exe --run-guest-test <it> --test-dir <folder> --log <file>
# First h3lib-mod\build.ps1, whose files it takes. Needs Python and openssl.
param([string]$Ndk = $env:ANDROID_NDK_HOME, [string]$Dotnet = 'D:\dotnet\dotnet.exe', [switch]$Venture)
$ErrorActionPreference = 'Stop'
if (-not $Ndk) { $Ndk = 'D:\Android\android-ndk-r30' }
$mod = "$PSScriptRoot\..\h3lib-mod"; $out = "$PSScriptRoot\build"; $clang = "$Ndk\toolchains\llvm\prebuilt\windows-x86_64\bin\clang.exe"
if (-not (Test-Path "$mod\build\files\H3Lib.dll")) { throw 'Run h3lib-mod\build.ps1 first' }
if (-not (Get-Command openssl -ErrorAction SilentlyContinue)) { $env:PATH += ';C:\Program Files\Git\mingw64\bin;C:\Program Files\Git\usr\bin' }
$env:DOTNET_ROOT = Split-Path $Dotnet; $env:DOTNET_NOLOGO = '1'; $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

& $Dotnet build "$PSScriptRoot\QuestCheck.csproj" -c Release -v q
if ($LASTEXITCODE) { throw 'Check.dll did not build' }
$lib = if ($Venture) { 'venture' } else { 'lib' }
foreach ($d in 'files', $lib) { if (Test-Path "$out\$d") { Remove-Item "$out\$d" -Recurse -Force }; New-Item -ItemType Directory "$out\$d" | Out-Null }
Copy-Item "$mod\build\files\*", "$PSScriptRoot\bin\Release\net10.0\Check.dll" "$out\files"

# As in h3lib-mod\build.ps1.
$stream = [IO.File]::Create("$out\pack.bin")
foreach ($f in Get-ChildItem "$out\files" | Sort-Object Name) {
    $head = New-Object byte[] 64
    [Text.Encoding]::ASCII.GetBytes($f.Name).CopyTo($head, 0); [BitConverter]::GetBytes([long]$f.Length).CopyTo($head, 56)
    $data = [IO.File]::ReadAllBytes($f.FullName)
    $stream.Write($head, 0, 64); $stream.Write($data, 0, $data.Length)
    $stream.Write((New-Object byte[] 16), 0, (16 - $data.Length % 16) % 16)
}
$stream.Close()
$own = "#define HOME `"/data/data/$(if ($Venture) { 'org.venture.guesttests' } else { 'org.h3lib.questcheck' })/files`""
Set-Content "$out\check.h" $own -Encoding ascii
Set-Content "$out\host.h" $own, '#define ENTRY "Check.dll"', '#define PACK "pack.bin"', "#define BUILD `"$((Get-FileHash "$out\pack.bin").Hash)`"", '#define VERSION "check"' -Encoding ascii
$flags = '--target=aarch64-linux-android32', '-shared', '-fPIC', '-O2', '-std=c17', '-Wall', '-Wextra', '-Werror', '-fvisibility=hidden', '-s', '-Wl,--no-undefined', '-Wl,-z,max-page-size=16384'
Push-Location $out
try {
    & $clang @flags -include host.h -o "$lib\libh3lib.so" "$mod\native\host.c" -llog -ldl
    if ($LASTEXITCODE) { throw 'host.c did not compile' }
    & $clang @flags -include check.h '-Wl,-soname,libquestcheck.so' -o "$lib\libquestcheck.so" "$PSScriptRoot\native\check.c" -llog -ldl -landroid
    if ($LASTEXITCODE) { throw 'check.c did not compile' }
}
finally { Pop-Location }
if ($Venture) { return }
python "$PSScriptRoot\pack_apk.py" "$out\questcheck.apk" "$out\key" "$out\lib\libh3lib.so" "$out\lib\libquestcheck.so"
if ($LASTEXITCODE) { throw 'the .apk was not made' }
