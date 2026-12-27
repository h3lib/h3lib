# One test run at a time, whichever session or project it is from. test-run.ps1 and test-version.ps1 stand in line by themselves; anything
# else that starts the game goes through this, from any folder:
#   D:\H3VR2\tools\test-queue.ps1 -Who 'Toppings' -About 'keeping an item' { param($Run) .\testitems\try.ps1 -Run $Run }
#   D:\H3VR2\tools\test-queue.ps1            who is testing and who is next
#   D:\H3VR2\tools\test-queue.ps1 -Clear     after a run was cut off AND the game was put back: lets the others go again
# The script gets a free run number; with -Runs 3 there are three, from that one on. It must put the game back itself, as always.
#   -StopOn 'text'  the line that ends the script's test, for the small window       -NoWindow   leaves the window out
#   -Limit 220      seconds the game runs at most, only shown in the window          -Wait 60    minutes to stand in line at most
param([Parameter(Position = 0)][scriptblock]$Do, [string]$Who, [string]$About, [int]$Runs = 1, [string]$StopOn = 'test done', [int]$Limit = 220,
    [int]$Wait = 60, [switch]$NoWindow, [switch]$Clear)
. "$PSScriptRoot\test-lock.ps1"
. "$PSScriptRoot\test-window.ps1"

if ($Clear) {
    $left = @(Get-TestLeftovers)
    if ($left) { "NOT cleared, the game isn't as it was: $($left -join ', ')"; return }
    $cut = @(Get-TestQueue | Where-Object state -eq 'cut off')
    $cut | ForEach-Object { Remove-Item $_.file; "cleared $(Format-Turn $_)" }
    if (-not $cut) { 'nothing to clear' }
    return
}
if (-not $Do) {
    $all = @(Get-TestQueue)
    $all | ForEach-Object { "$($_.state), since $(if ($_.began) { $_.began } else { $_.asked }): $(Format-Turn $_)" }
    if (-not $all) { 'nobody is testing or waiting' }
    if (-not ($all | Where-Object state -ne 'waiting')) { Get-TestLeftovers | ForEach-Object { "not from the queue: $_" } }
    return
}
if (-not $Who -or -not $About) { throw 'say who is testing (-Who) and what (-About); the others and the owner see it' }

$turn = Enter-TestQueue $Who $About -Runs $Runs -Wait $Wait
$log = "$testBackup\run$($turn.Run).log"
$ended = $false
try {
    if ($turn.Own -and -not $NoWindow) {
        Start-TestWindow $log "H3VR2 test run $($turn.Run)" "${Who}: $About" $Limit $StopOn
        for ($i = 1; $i -lt $Runs; $i++) { Set-TestStatus $log "$testBackup\run$($turn.Run + $i).log" 'also' }
    }
    & $Do $turn.Run *>&1 | Tee-Object -Variable said
    $ended = $true
}
catch { $ended = $true; $broke = "$_"; throw }   # not when it's stopped from outside; then only finally runs
finally {
    $wrong = @(@($said | ForEach-Object { "$_" }) -match '(as before|as it was|same|matches backup|is there): False|NOT PUT BACK') + @(if ($broke) { "the script stopped: $broke" }) + @(Get-TestLeftovers)
    if ($turn.Own) {
        if ($ended) { Stop-TestWindow $log (-not $wrong) $(if ($wrong) { $wrong -join '. ' } else { 'The test script has put everything back.' }) }
        else { Stop-TestWindow $log $false 'The test was cut off, so the save, mods and settings may not be back. Ask the agent to clean up.' }
    }
    Exit-TestQueue $turn -CutOff:(-not $ended)
}
