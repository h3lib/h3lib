# Builds H3Lib for RETUBED: bin\H3Lib, a folder for BepInEx\plugins. Usage: .\h3lib-pc\build.ps1 [-Dotnet <dotnet.exe>] [-Game <recompdata>] [-Runtime <folder with coreclr.dll>]
param(
    [string]$Dotnet = 'D:\dotnet\dotnet.exe',
    [string]$Game = 'D:\RETUBED\app\recompdata',
    [string]$Runtime = 'D:\dotnet\shared\Microsoft.NETCore.App\10.0.16'
)
$ErrorActionPreference = 'Stop'
& $Dotnet build "$PSScriptRoot\..\h3lib-mod\H3Lib.csproj" -c Release -v q --nologo
if ($LASTEXITCODE) { throw 'H3Lib.dll failed' }
& $Dotnet build "$PSScriptRoot\h3lib-pc.csproj" -c Release -v q --nologo "-p:Game=$Game"
if ($LASTEXITCODE) { throw 'H3Lib.PC.dll failed' }
$out = "$PSScriptRoot\bin\H3Lib"
New-Item -ItemType Directory -Force "$out\dotnet" | Out-Null
Copy-Item "$PSScriptRoot\bin\Release\netstandard2.1\H3Lib.PC.dll", "$PSScriptRoot\..\h3lib-mod\bin\Release\net10.0\H3Lib.dll" $out
Copy-Item "$Runtime\*.dll" "$out\dotnet"
"{0}, {1:0} MB" -f $out, ((Get-ChildItem $out -Recurse -File | Measure-Object Length -Sum).Sum / 1MB)
