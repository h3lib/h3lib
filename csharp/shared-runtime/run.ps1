# Tries it in the game, with none of the user's mods, and puts everything back.   .\run.ps1 -Run 187
param([Parameter(Mandatory)][int]$Run, [int]$Limit = 200, [string]$StopOn = '[SharedRt] all done')
$tools = 'D:\H3VR2\tools'; $kept = 'D:\H3VR2\test-backup'
if (Get-Process *venture* -ErrorAction SilentlyContinue) { 'Venture is open; not testing'; return }
if (Test-Path "$kept\run$Run.log") { "run $Run exists already"; return }
$a = Get-ChildItem "$env:LOCALAPPDATA\Venture\data\users\*\com.rustltd.h3vr2@*" -Directory | Select-Object -First 1
$md = "$($a.FullName)\external\ModData\com.rustltd.h3vr2"; $inside = "$($a.FullName)\files\h3rt"
function Get-Differences {
    foreach ($d in 'Modloader', 'Mods') {
        $now, $then = "$md\$d", "$kept\pre-test\$d" | ForEach-Object { $root = $_; , @('x'; Get-ChildItem $root -Recurse -File | ForEach-Object { $_.FullName.Substring($root.Length) + ' ' + (Get-FileHash $_.FullName).Hash }) }
        Compare-Object $now $then | ForEach-Object { "$d $($_.SideIndicator) $($_.InputObject)" }
    }
    $now, $then = "$md\*.cfg", "$kept\cfg-before-tweakr\*.cfg" | ForEach-Object { , @('x'; Get-ChildItem $_ | ForEach-Object { $_.Name + ' ' + (Get-FileHash $_.FullName).Hash }) }
    Compare-Object $now $then | ForEach-Object { "cfg $($_.SideIndicator) $($_.InputObject)" }
}
$before = @(Get-Differences)
if ($before) { 'The mods or settings are not as in the backup; not testing:'; $before; return }
if ((Test-Path "$md\h3rt") -or (Test-Path $inside)) { 'There is an h3rt folder left already; not testing'; return }
$own = (Get-ChildItem "$md\Mods" -Directory).Name
try {
    Copy-Item "$PSScriptRoot\build\h3rt" "$md\h3rt" -Recurse
    & "$tools\run-sim-test.ps1" -Log "$kept\run$Run.log" -Seconds $Limit -Install "$tools\test-autohub", $PSScriptRoot -Remove $own -StopOn $StopOn -StopDelay 3 -Quiet
}
finally {
    for ($i = 0; $i -lt 20 -and (Get-Process venture-runtime -ErrorAction SilentlyContinue); $i++) { Start-Sleep 1 }
    Remove-Item "$md\h3rt", $inside -Recurse -Force -ErrorAction SilentlyContinue
    & "$tools\restore-mods.ps1" -Remove sharedrt | Out-Null
    & "$tools\restore-mods.ps1"
    $after = @(Get-Differences)
    "mods and settings match the backup: $($after.Count -eq 0)"; $after
    "nothing of the test is left: $(-not (Test-Path "$md\h3rt") -and -not (Test-Path $inside))"
}
