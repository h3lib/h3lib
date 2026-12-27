# Runs H3VR2 on Meta XR Simulator for a fixed time with no input, and writes the game log to a file.
# The game reaches the hub on its own, so VendOS.Start hooks run. Close Venture first.
# Usage: .\run-sim-test.ps1 -Log <file> [-Seconds 150] [-Install <mod folder> ...] [-Remove <mod id> ...]
#                           [-StopOn <text> [-StopDelay 5]]
#   -StopOn ends the run early: once the game log has a line containing <text> (plain text, not a
#   regex), it waits -StopDelay seconds for the lines after it, then stops venture-runtime.
#   -Seconds is still the upper limit. Example: -StopOn '[SandboxVendo] copy started'.
#   -Install copies each mod's build\<so> and mod.json into the game's ModData before starting.
#   -Remove takes installed mods out first (by id), e.g. the C++ sandboxvendo when testing the C# one.
#   -Quiet (needs -StopOn) shows the game on the second virtual desktop and plays it on -Speaker, so the PC stays usable. It runs a
#   copy of Venture's runtime, test-backup\venture, as Windows remembers a program's output by its path.
#   A window with a camera to fly around the game opens while it runs (freecam.ps1). -NoFreecam leaves it out, for measuring the frame rate.
# It only runs inside a turn of the test queue: test-queue.ps1 -Who <who> -About <what> { .\run-sim-test.ps1 ... }
# ModData is not put back afterwards: back it up before, restore it after (restore-mods.ps1).
# The player's save is: the game saves while it runs, so it is copied to test-backup\saves\<time> first and
# put back when the game has exited. The last 10 copies are kept.

param(
    [Parameter(Mandatory = $true)][string]$Log,
    [int]$Seconds = 150,
    [string[]]$Install = @(),
    [string[]]$Remove = @(),
    [string]$StopOn = '',
    [int]$StopDelay = 5,
    [switch]$Quiet,
    [string]$Speaker = 'Digital Audio (S/PDIF)',
    [switch]$NoFreecam
)

$ErrorActionPreference = 'Stop'
$app = Get-ChildItem "$env:LOCALAPPDATA\Venture\data\users\*\com.rustltd.h3vr2@*" -Directory | Select-Object -First 1
$md = Join-Path $app.FullName 'external\ModData\com.rustltd.h3vr2'
$game = Get-ChildItem 'D:\Venture Games\com.rustltd.h3vr2' -Directory | Where-Object Name -like '*-*' | Select-Object -First 1
if (-not $env:H3VR2_TEST_TURN) { throw 'start this through tools\test-queue.ps1, so that sessions do not test over each other' }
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

if (-not $NoFreecam) { . D:\H3VR2\tools\freecam.ps1; Start-Freecam $md }

$sim = Get-ChildItem 'C:\Program Files\MetaXRSimulator' -Directory | Sort-Object Name -Descending | Select-Object -First 1
$env:XR_RUNTIME_JSON = Join-Path $sim.FullName 'meta_openxr_simulator.json'
$env:XR_API_LAYER_PATH = 'D:\germAIne\venture-xrsim-fix'
$env:XR_ENABLE_API_LAYERS = 'XR_APILAYER_TOM_venture_xrsim_fix'

# The runtime writes to stderr; with 'Stop', Windows PowerShell would treat that as fatal.
$ErrorActionPreference = 'Continue'
$save = Join-Path $app.FullName 'external-data\files\SaveData'
$prefs = Join-Path $app.FullName 'shared_prefs'
$copies = Join-Path $PSScriptRoot '..\test-backup\saves'
$copy = Join-Path $copies (Get-Date -Format 'yyyy-MM-dd_HH-mm-ss')
function Get-Hashes($dir) { Get-ChildItem $dir -Recurse -File | Sort-Object FullName | ForEach-Object { $_.FullName.Substring((Resolve-Path $dir).Path.Length) + ' ' + (Get-FileHash $_.FullName).Hash } }
New-Item -ItemType Directory $copy -Force | Out-Null
Copy-Item $save "$copy\SaveData" -Recurse -Force
Copy-Item $prefs "$copy\shared_prefs" -Recurse -Force
if (Compare-Object @(Get-Hashes $save) @(Get-Hashes "$copy\SaveData")) { throw "couldn't copy the save; not running" }

try {
$exe = "$env:LOCALAPPDATA\Programs\Venture\venture-runtime.exe"
if (-not $StopOn) {
    & $exe --game $game.FullName --package com.rustltd.h3vr2 --run-seconds $Seconds --log $Log *> "$Log.stdout.txt"
    "exit $LASTEXITCODE"
    return
}

# With -StopOn the runtime runs as its own process, so the log can be watched while it runs.
Remove-Item $Log -ErrorAction SilentlyContinue
if ($Quiet) {
    $own = Join-Path $PSScriptRoot '..\test-backup\venture'
    robocopy (Split-Path $exe) $own /MIR /NJH /NJS /NDL /NFL /NP | Out-Null
    $exe = (Resolve-Path "$own\venture-runtime.exe").Path
    $env:VENTURE_PC_AUDIO = '1'   # the PC's speaker, not the one the simulator names
    . "$PSScriptRoot\quiet-window.ps1"
}
$runArgs = @('--game', "`"$($game.FullName)`"", '--package', 'com.rustltd.h3vr2',
    '--run-seconds', $Seconds, '--log', "`"$Log`"")
$p = Start-Process $exe -ArgumentList $runArgs -NoNewWindow -PassThru `
    -RedirectStandardOutput "$Log.stdout.txt" -RedirectStandardError "$Log.stderr.txt"
$start = Get-Date
$seen = $false
$heard = $chosen = $false
$tries = 0
while (-not $p.HasExited) {
    for ($i = 0; $i -lt 4; $i++) {
        Start-Sleep -Milliseconds 250
        if (-not $Quiet) { continue }
        # The game runs in a second venture-runtime, which starts the simulator, whose window it is.
        $all = Get-CimInstance Win32_Process -Filter "name='venture-runtime.exe' or name='MetaXRSimulator.exe'"
        $child = ($all | Where-Object ParentProcessId -eq $p.Id | Select-Object -First 1).ProcessId
        if (-not $child) { continue }
        if ($tries -lt 20 -and -not $chosen) { $tries++; $chosen = Set-Speaker $child $Speaker }   # it refuses at first
        foreach ($sim in $all | Where-Object ParentProcessId -eq $child) { if (Move-ToSecondDesktop $sim.ProcessId) { Write-Host 'moved the window to another desktop' } }
    }
    if ($Quiet -and -not $heard -and (Test-Path $Log) -and ($line = Select-String -Path $Log -Pattern "Audio output device '(.*?)' via" | Select-Object -Last 1)) {
        $heard = $true
        Write-Host "sound: $($line.Matches[0].Groups[1].Value)"
        if ($line.Line -notlike "*$Speaker*") { Write-Host "not on ${Speaker}, so muted: $(Set-Mute $child)" }
    }
    if (-not $seen -and (Test-Path $Log) -and (Select-String -Path $Log -SimpleMatch -Pattern $StopOn -Quiet)) {
        $seen = $true
        Write-Host ("found '{0}' after {1:N0} s; stopping in {2} s" -f $StopOn, ((Get-Date) - $start).TotalSeconds, $StopDelay)
        if ($p.WaitForExit($StopDelay * 1000)) { break }
        Stop-Process -Id $p.Id -Force
        $p.WaitForExit()
        "stopped early"
        return
    }
}
if (-not $seen) { Write-Host "'$StopOn' never appeared" }
"exit $($p.ExitCode)"
}
finally {
    for ($i = 0; $i -lt 20 -and (Get-Process venture-runtime -ErrorAction SilentlyContinue); $i++) { Start-Sleep 1 }
    if (-not $NoFreecam) { Stop-Freecam $md }
    if (Get-Process venture-runtime -ErrorAction SilentlyContinue) { Write-Host "SAVE NOT PUT BACK: the game is still running. The copy is $copy" }
    else {
        robocopy "$copy\SaveData" $save /MIR /NJH /NJS /NDL /NFL /NP | Out-Null
        robocopy "$copy\shared_prefs" $prefs /MIR /NJH /NJS /NDL /NFL /NP | Out-Null
        $global:LASTEXITCODE = 0   # robocopy's 1 means it copied something, but looks like a failed run
        $same = -not (Compare-Object @(Get-Hashes $save) @(Get-Hashes "$copy\SaveData")) -and -not (Compare-Object @(Get-Hashes $prefs) @(Get-Hashes "$copy\shared_prefs"))
        Write-Host "the player's save is as before: $same"
        Get-ChildItem $copies -Directory | Sort-Object Name -Descending | Select-Object -Skip 10 | Remove-Item -Recurse -Force
    }
}
