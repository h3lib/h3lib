# Builds H3Lib for RETUBED: bin\H3Lib, a folder for BepInEx\plugins, and bin\H3Lib-H3Lib-<version>.zip, which RETUBED's Mods page installs.
#   .\h3lib-pc\build.ps1 [-Dotnet <dotnet.exe>] [-Game <recompdata>] [-Runtime <folder with coreclr.dll>]
param(
    [string]$Dotnet = 'D:\dotnet\dotnet.exe',
    [string]$Game = 'D:\RETUBED\app\recompdata',
    [string]$Runtime = 'D:\dotnet\shared\Microsoft.NETCore.App\10.0.16'
)
$ErrorActionPreference = 'Stop'
$version = (Get-Content "$PSScriptRoot\..\h3lib-mod\mod.json" -Raw | ConvertFrom-Json).version
foreach ($f in '..\h3lib-mod\H3Lib.csproj', '..\H3Lib\src\Mod.cs', 'src\Plugin.cs') {
    if (-not (Select-String -Path "$PSScriptRoot\$f" -Pattern "`"$version`"|>$version<" -Quiet)) { throw "$f has another version than mod.json, $version" }
}
& $Dotnet build "$PSScriptRoot\..\h3lib-mod\H3Lib.csproj" -c Release -v q --nologo
if ($LASTEXITCODE) { throw 'H3Lib.dll failed' }
& $Dotnet build "$PSScriptRoot\h3lib-pc.csproj" -c Release -v q --nologo "-p:Game=$Game"
if ($LASTEXITCODE) { throw 'H3Lib.PC.dll failed' }

$out = "$PSScriptRoot\bin\H3Lib"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory "$out\dotnet" | Out-Null
Copy-Item "$PSScriptRoot\bin\Release\netstandard2.1\H3Lib.PC.dll", "$PSScriptRoot\..\h3lib-mod\bin\Release\net10.0\H3Lib.dll" $out
# Not those for debuggers, other garbage collectors, dotnet.exe and HTTP/3. The class library stays whole, as on Quest: mods may use any of it.
$unused = 'mscordaccore*', 'mscordbi*', 'Microsoft.DiaSymReader.Native*', 'clrgc*', 'hostpolicy*', 'msquic*'
Get-ChildItem "$Runtime\*.dll" -Exclude $unused | Copy-Item -Destination "$out\dotnet"
$root = Resolve-Path "$Runtime\..\..\.."
Copy-Item "$root\LICENSE.txt", "$root\ThirdPartyNotices.txt" "$out\dotnet"
Copy-Item "$PSScriptRoot\package\README.md" $out
Copy-Item "$PSScriptRoot\..\..\LICENSE" "$out\LICENSE.txt"
(Get-Content "$PSScriptRoot\package\manifest.json" -Raw).Replace('VERSION', $version) | Set-Content "$out\manifest.json" -Encoding ascii

# Zipped by hand: Windows PowerShell writes "\" in the names.
$zip = "$PSScriptRoot\bin\H3Lib-H3Lib-$version.zip"
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
if (Test-Path $zip) { Remove-Item $zip }
$archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    foreach ($f in Get-ChildItem $out -Recurse -File) {
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $f.FullName, $f.FullName.Substring($out.Length + 1).Replace('\', '/'), 'Optimal') | Out-Null
    }
}
finally { $archive.Dispose() }
"{0}, {1:0} MB; installed {2:0} MB" -f $zip, ((Get-Item $zip).Length / 1MB), ((Get-ChildItem $out -Recurse -File | Measure-Object Length -Sum).Sum / 1MB)
