# One full test run: installs the test mods, starts the game on the simulator, waits for the test mod to finish, prints
# failures, then puts the player's save, mods and settings back and says whether they match the backup.
# Needs tools\run-sim-test.ps1's setup and the backups in test-backup (pre-test, cfg-before-tweakr).
# It waits in line first if another session is testing (test-queue.ps1).
#   -Run 156                      number of the log and pictures: test-backup\run156*. Without it, the next free one
#   -Who 'Guide guesses'          which session this is, for the others in line
#   -Cfg 'damage=on'              apptest.cfg, lines split by ";"      -Press 'MODR|Cursed'   opens an app and clicks
#   -Extra <mod folder>,...       more mods to install                 -Without modrcs,...    mods to leave out
#   -Show 'text'                  also print passed checks with it     -Limit 220             seconds at most
#   -Freecam                      a window to fly around the game while it is tested. Not for runs that measure the frame rate
#   -About 'why this run'         shown in the small window (test-window.ps1)                 -NoWindow   leaves it out
param([int]$Run, [string]$Show, [string]$Press, [string[]]$Extra = @(), [string]$Cfg, [string[]]$Without = @(), [int]$Limit = 220, [string]$About, [switch]$NoWindow, [string]$Who = 'H3Lib', [switch]$Freecam)
. "$PSScriptRoot\test-lock.ps1"
. "$PSScriptRoot\test-window.ps1"
if (-not $About) { $About = if ($Press) { "Pressing $Press" } elseif ($Cfg) { "Settings: $Cfg" } else { 'The whole suite' } }
$turn = Enter-TestQueue $Who $About -Run $Run
$Run = $turn.Run; $log = "D:\H3VR2\test-backup\run$Run.log"; $began = $ended = $false
try {
if (Get-Process *venture* -ErrorAction SilentlyContinue) { "Venture is open; not testing"; return }
$a = Get-ChildItem "$env:LOCALAPPDATA\Venture\data\users\*\com.rustltd.h3vr2@*" -Directory | Select-Object -First 1; $md = "$($a.FullName)\external\ModData\com.rustltd.h3vr2"
function Hashes($files) { $files | Get-FileHash | ForEach-Object Hash }
$x = Compare-Object (Hashes (Get-ChildItem "$md\*.cfg")) (Hashes (Get-ChildItem "D:\H3VR2\test-backup\cfg-before-tweakr\*.cfg"))
if ($x) { "settings changed since the backup; not testing"; return }
if ($turn.Own -and -not $NoWindow) { Start-TestWindow $log "H3VR2 test run $Run" "${Who}: $About" $Limit }
$began = $true
if ($Cfg) { ($Cfg -split ";") | Set-Content "$md\apptest.cfg" -Encoding ascii }
if ($Press) { "press=$Press" | Set-Content "$md\apptest.cfg" -Encoding ascii }
D:\H3VR2\tools\run-sim-test.ps1 -Log $log -Seconds $Limit -Install (@("D:\H3VR2\tools\test-autohub", "D:\H3VR2\csharp\apptest") + $Extra) -Remove $Without -StopOn '[AppTest] app test done' -StopDelay 1 -Quiet -InformationVariable said -Freecam:$Freecam
Set-TestStatus $log 'Putting the mods and settings back'
Get-Content $log -Encoding UTF8 | Select-String -CaseSensitive "Fatal signal|Exit code: 1|\[AppTest\] (FAILED|app test|ok: ($Show))| [EW] \[AppTest" | Select-Object -First 50 | ForEach-Object { $_.Line.Substring(0, [Math]::Min(300, $_.Line.Length)) }
for ($i = 0; $i -lt 10 -and (Get-Process venture-runtime -ErrorAction SilentlyContinue); $i++) { Start-Sleep 1 }
if ($Cfg) { Remove-Item "$md\apptest.cfg" -ErrorAction SilentlyContinue }
Get-ChildItem "$md\apptest-*.png" | ForEach-Object { Move-Item $_.FullName ("D:\H3VR2\test-backup\run$Run" + $_.Name.Substring(7)) -Force }
D:\H3VR2\tools\restore-mods.ps1
if ($Extra) { D:\H3VR2\tools\restore-mods.ps1 -Remove @($Extra | ForEach-Object { (Get-Content "$_\mod.json" -Raw | ConvertFrom-Json).id }) | Out-Null }
$back = @(
foreach ($d in 'Modloader','Mods') { $x = Compare-Object (Hashes (Get-ChildItem "$md\$d" -Recurse -File)) (Hashes (Get-ChildItem "D:\H3VR2\test-backup\pre-test\$d" -Recurse -File)); "$d matches backup: $($null -eq $x)" }
foreach ($f in 'cursed','h3mp2','modr') { "$f.cfg same: " + ((Hashes (Get-Item "$md\$f.cfg")) -eq (Hashes (Get-Item "D:\H3VR2\test-backup\cfg-before-tweakr\$f.cfg"))) }
)
$back
$ended = $true
$wrong = @($back | Where-Object { $_ -notlike '*: True' })
if (-not ("$said" -like "*save is as before: True*")) { $wrong += "the player's save was not put back" }
Stop-TestWindow $log (-not $wrong) $(if ($wrong) { 'Not as it was before: ' + ($wrong -join ', ') } else { 'The save, mods and settings are as before.' })
}
finally {
    $cut = $began -and -not $ended
    if ($cut) { Stop-TestWindow $log $false 'The test was cut off, so the save, mods and settings may not be back. Ask the agent to clean up.' }
    Exit-TestQueue $turn -CutOff:$cut
}
