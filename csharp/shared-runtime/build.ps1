# Builds build\libsharedrt.so and build\h3rt: the runtime, its libraries, Host.dll, Shared.dll and mods\*.dll.
param([string]$Ndk = 'D:\Android\android-ndk-r30', [string]$Dotnet = 'D:\dotnet\dotnet.exe')
$ErrorActionPreference = 'Stop'
$pack = Get-ChildItem "$env:USERPROFILE\.nuget\packages\microsoft.netcore.app.runtime.linux-bionic-arm64" -Directory | Sort-Object Name | Select-Object -Last 1
$pack = "$($pack.FullName)\runtimes\linux-bionic-arm64"
$env:DOTNET_ROOT = Split-Path $Dotnet; $env:DOTNET_NOLOGO = '1'; $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$out = "$PSScriptRoot\build"; $rt = "$out\h3rt"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory "$rt\mods\h3" | Out-Null

& "$Ndk\toolchains\llvm\prebuilt\windows-x86_64\bin\clang.exe" --target=aarch64-linux-android29 -shared -fPIC -O2 -std=c17 -Wall -Wextra -Werror `
    -fvisibility=hidden -s '-Wl,--no-undefined' '-Wl,-z,max-page-size=16384' -o "$out\libsharedrt.so" "$PSScriptRoot\native\host.c" -llog -ldl
if ($LASTEXITCODE) { throw 'host.c did not compile' }
& "$Ndk\toolchains\llvm\prebuilt\windows-x86_64\bin\clang.exe" --target=aarch64-linux-android29 -shared -fPIC -O2 -funwind-tables -s `
    -o "$rt\liboriginal.so" "$PSScriptRoot\native\original.c"
if ($LASTEXITCODE) { throw 'original.c did not compile' }
foreach ($p in 'Host', 'ModA', 'ModB', 'ModC', 'Tunr') {
    & $Dotnet build "$PSScriptRoot\$p" -c Release -v q
    if ($LASTEXITCODE) { throw "$p did not build" }
}
Copy-Item "$pack\lib\net10.0\*.dll", "$pack\native\System.Private.CoreLib.dll", "$pack\native\libcoreclr.so", "$pack\native\libSystem.Native.so" $rt
foreach ($p in 'Host', 'Shared', 'H3Lib') { Copy-Item "$PSScriptRoot\$p\bin\Release\net10.0\$p.dll" $rt }
foreach ($p in 'ModA', 'ModB') { Copy-Item "$PSScriptRoot\$p\bin\Release\net10.0\$p.dll" "$rt\mods" }
foreach ($p in 'ModC', 'Tunr') { Copy-Item "$PSScriptRoot\$p\bin\Release\net10.0\$p.dll" "$rt\mods\h3" }
"{0} files, {1:0.0} MB" -f (Get-ChildItem $rt -Recurse -File).Count, ((Get-ChildItem $rt -Recurse -File | Measure-Object Length -Sum).Sum / 1MB)
