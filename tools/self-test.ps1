# Runs your mod's self-tests (SelfTest.Add in your code) in the game and shows what passed.
#   .\tools\self-test.ps1 mymod
#   .\tools\self-test.ps1 mymod -Data <folder>     only that ModData folder: the one with your mods' .cfg files
# It asks you to start the game, waits, and prints the report. Build and install your mod first. The exit code is 0 if all passed.
# -Retubed: the folder with RETUBED.exe, if it isn't C:\RETUBED.
param([Parameter(Mandatory)] [string]$Mod, [string]$Data, [string]$Retubed = 'C:\RETUBED', [int]$Minutes = 10)
$ErrorActionPreference = 'Stop'

# Every game on this PC is told, and the one you start answers.
$folders = @(if ($Data) { $Data } else {
    "$env:LOCALAPPDATA\Venture\data\users\*\com.rustltd.h3vr2*\external\ModData\com.rustltd.h3vr2", "$Retubed\recompdata\mods\BepInEx\config\H3Lib"
}) | Where-Object { Test-Path $_ } | ForEach-Object { (Get-Item $_).FullName }
if (-not $folders) { throw 'no game with H3Lib found. Start the game once with H3Lib installed, or give the folder with -Data, or -Retubed <where RETUBED.exe is>' }

$passed = $false
try {
    foreach ($f in $folders) {
        Remove-Item "$f\selftest-$Mod.txt" -ErrorAction SilentlyContinue
        [IO.File]::WriteAllText("$f\selftest.cfg", "run=$Mod`n")
    }
    'Start the game now. If it was open, close it first. The tests begin a few seconds after you are in.'
    $until = (Get-Date).AddMinutes($Minutes); $shown = 0
    while ($true) {
        if ((Get-Date) -gt $until) { throw "no outcome after $Minutes minutes. Is $Mod installed and switched on? Does it call SelfTest.Add in OnLoad? Is H3Lib 0.17 or newer?" }
        Start-Sleep -Milliseconds 500
        $report = $folders | ForEach-Object { "$_\selftest-$Mod.txt" } | Where-Object { Test-Path $_ } | Select-Object -First 1
        if (-not $report) { continue }
        $lines = @(Get-Content $report -Encoding UTF8)
        for (; $shown -lt $lines.Count; $shown++) { $lines[$shown] }
        if ($lines.Count -and $lines[-1] -match '^(PASS|FAIL): ') { $passed = $lines[-1] -match '^PASS'; break }
    }
}
finally { foreach ($f in $folders) { Remove-Item "$f\selftest.cfg" -ErrorAction SilentlyContinue } }   # the next start is a normal one
if ($passed) { exit 0 } else { exit 1 }
