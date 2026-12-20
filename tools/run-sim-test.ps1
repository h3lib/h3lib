# Runs H3VR2 on Meta XR Simulator for a fixed time with no input, and writes the game log to a file.
# The game reaches the hub on its own, so VendOS.Start hooks run. Close Venture first.
# Usage: .\run-sim-test.ps1 -Log <file> [-Seconds 150] [-Install <mod folder> ...] [-Remove <mod id> ...]
#   -Install copies each mod's build\<so> and mod.json into the game's ModData before starting.
#   -Remove takes installed mods out first (by id), e.g. the C++ sandboxvendo when testing the C# one.
# Nothing is put back afterwards: back up ModData before, restore it after.

param(
    [Parameter(Mandatory = $true)][string]$Log,
    [int]$Seconds = 150,
    [string[]]$Install = @(),
    [string[]]$Remove = @()
)

$ErrorActionPreference = 'Stop'
$app = Get-ChildItem "$env:LOCALAPPDATA\Venture\data\users\*\com.rustltd.h3vr2@*" -Directory | Select-Object -First 1
$md = Join-Path $app.FullName 'external\ModData\com.rustltd.h3vr2'
$game = Get-ChildItem 'D:\Venture Games\com.rustltd.h3vr2' -Directory | Where-Object Name -like '*-*' | Select-Object -First 1
if (Get-Process venture, venture-runtime -ErrorAction SilentlyContinue) { throw "Venture is running; close it first" }

foreach ($id in $Remove) {
    Remove-Item -Recurse -Force "$md\Mods\$id", "$md\Modloader\early_mods\lib$id.so" -ErrorAction SilentlyContinue
    Write-Host "removed $id"
}

foreach ($dir in $Install) {
    $mod = Get-Content (Join-Path $dir 'mod.json') -Raw | ConvertFrom-Json
    $so = Join-Path $dir "build\$($mod.modFiles[0])"
    New-Item -ItemType Directory -Force "$md\Mods\$($mod.id)" | Out-Null
    Copy-Item $so, (Join-Path $dir 'mod.json') "$md\Mods\$($mod.id)\" -Force
    Copy-Item $so "$md\Modloader\early_mods\" -Force
    Write-Host "installed $($mod.id) $($mod.version)"
}

$sim = Get-ChildItem 'C:\Program Files\MetaXRSimulator' -Directory | Sort-Object Name -Descending | Select-Object -First 1
$env:XR_RUNTIME_JSON = Join-Path $sim.FullName 'meta_openxr_simulator.json'
$env:XR_API_LAYER_PATH = 'D:\germAIne\venture-xrsim-fix'
$env:XR_ENABLE_API_LAYERS = 'XR_APILAYER_TOM_venture_xrsim_fix'

# The runtime writes to stderr; with 'Stop', Windows PowerShell would treat that as fatal.
$ErrorActionPreference = 'Continue'
& "$env:LOCALAPPDATA\Programs\Venture\venture-runtime.exe" --game $game.FullName --package com.rustltd.h3vr2 `
    --run-seconds $Seconds --log $Log *> "$Log.stdout.txt"
"exit $LASTEXITCODE"
