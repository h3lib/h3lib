# The line of test runs, so that sessions don't start the game over each other. For scripts; by hand it's test-queue.ps1. Dot-source it, then:
#   $turn = Enter-TestQueue <who> <about> [-Run 0] [-Runs 1] [-Wait 60]    waits for our turn. $turn.Run is the run's number, a free one with -Run 0 or if it's taken.
#                                                                         Throws when there won't be a turn.
#   Exit-TestQueue $turn [-CutOff]    lets the next one go. With -CutOff nobody goes until the game was put back and test-queue.ps1 -Clear.
# Inside a turn (also in a script that one starts) Enter gives the same turn at once, with Own = $false, and Exit does nothing.
# Each run in line is a file in test-backup\queue. One whose process is gone is dropped if it was waiting, and counts as cut off if it had begun.
$testBackup = 'D:\H3VR2\test-backup'   # always this one, also from another worktree or project
if ($env:H3VR2_TEST_BACKUP) { $testBackup = $env:H3VR2_TEST_BACKUP }   # to try the queue itself

function Use-QueueLock([scriptblock]$Do) {
    New-Item -ItemType Directory "$testBackup\queue" -Force | Out-Null
    $lock = $null
    for ($i = 0; -not $lock; $i++) {
        try { $lock = [IO.File]::Open("$testBackup\queue\lock", 'OpenOrCreate', 'ReadWrite', 'None') }
        catch { if ($i -gt 200) { throw "the test queue is locked: $($_.Exception.Message)" }; Start-Sleep -Milliseconds 50 }
    }
    try { & $Do } finally { $lock.Dispose() }
}
function Save-Turn($Turn) { [IO.File]::WriteAllText($Turn.file, ($Turn | ConvertTo-Json)) }
function Get-TestQueue {
    foreach ($f in Get-ChildItem "$testBackup\queue\*.json" -ErrorAction SilentlyContinue | Sort-Object Name) {
        try { $t = [IO.File]::ReadAllText($f.FullName) | ConvertFrom-Json } catch { continue }
        if (-not $t) { continue }
        $p = Get-Process -Id $t.process -ErrorAction SilentlyContinue
        # Windows gives a process number out again.
        $alive = $p -and (-not $p.StartTime -or [Math]::Abs($p.StartTime.Ticks - $t.processStart) -lt 1e7)
        if (-not $alive -and $t.state -eq 'waiting') { Remove-Item $f.FullName -ErrorAction SilentlyContinue; continue }
        if (-not $alive) { $t.state = 'cut off' }
        $t
    }
}
# What a run leaves behind when it wasn't put back, or while one that isn't in line is going.
function Get-TestLeftovers {
    if (Get-Process venture-runtime -ErrorAction SilentlyContinue | Where-Object { "$($_.Path)" -like "$testBackup\venture\*" }) { 'the test game is running' }
    foreach ($d in 'version-aside', 'testitems-moddata') { if (Test-Path "$testBackup\$d") { "there is test-backup\$d" } }
    foreach ($m in 'apptest', 'testautohub', 'testitems', 'testfreecam') {
        if (Test-Path "$env:LOCALAPPDATA\Venture\data\users\*\com.rustltd.h3vr2@*\external\ModData\com.rustltd.h3vr2\Mods\$m") { "the mod $m is in the game" }
    }
}
function Format-Turn($t) { "run $($t.run)$(if ($t.runs -gt 1) { "-$($t.run + $t.runs - 1)" }), $($t.who): $($t.about)" }

function Enter-TestQueue([string]$Who, [string]$About, [int]$Run = 0, [int]$Runs = 1, [int]$Wait = 60) {
    if ($env:H3VR2_TEST_TURN -and (Test-Path $env:H3VR2_TEST_TURN)) {
        $t = [IO.File]::ReadAllText($env:H3VR2_TEST_TURN) | ConvertFrom-Json
        if (-not $Run) { $Run = $t.run }
        return [pscustomobject]@{ Own = $false; Run = $Run; file = $t.file }
    }
    $turn = Use-QueueLock {
        # Two sessions that pick the same number would write over each other's log.
        if ($Run -and ((Test-Path "$testBackup\run$Run.log") -or (Get-TestQueue | Where-Object { $Run -ge $_.run -and $Run -lt $_.run + $_.runs }))) {
            Write-Host "run $Run is taken; using the next free number"
            $Run = 0
        }
        if (-not $Run) {
            $used = @(Get-ChildItem $testBackup -Filter 'run*' | ForEach-Object { if ($_.Name -match '^run(\d+)(-(\d+))?') { [int]$Matches[1]; if ($Matches[3]) { [int]$Matches[3] } } }) +
                @(Get-TestQueue | ForEach-Object { $_.run + $_.runs - 1 })
            $Run = [int]($used | Where-Object { $_ -lt 100000 } | Measure-Object -Maximum).Maximum + 1
        }
        $t = [pscustomobject]@{ who = $Who; about = $About; run = $Run; runs = $Runs; state = 'waiting'; process = $PID; processStart = (Get-Process -Id $PID).StartTime.Ticks
            asked = (Get-Date -Format s); began = ''; file = "$testBackup\queue\$((Get-Date).Ticks)-$PID.json" }
        Save-Turn $t
        $t
    }
    $until = (Get-Date).AddMinutes($Wait); $told = ''; $leftSince = $null; $go = $false
    try {
        while (-not $go) {
            $say = Use-QueueLock {
                $ahead = @(Get-TestQueue | Where-Object { $_.file -ne $turn.file -and ($_.state -ne 'waiting' -or $_.file -lt $turn.file) })
                $cut = $ahead | Where-Object state -eq 'cut off' | Select-Object -First 1
                if ($cut) { throw "not testing: a run was cut off ($(Format-Turn $cut)), so the game may not be as it was. Clean up as in AGENTS.md, then tools\test-queue.ps1 -Clear" }
                if ($ahead) { "in line, $($ahead.Count) before us; now $(Format-Turn $ahead[0])"; return }
                $left = @(Get-TestLeftovers)
                if ($left) { "waiting for a run that isn't in the queue: $($left -join ', ')"; return }
                $turn.state = 'running'; $turn.began = Get-Date -Format s
                Save-Turn $turn
            }
            if (-not $say) { $go = $true; break }
            if ($say -like 'waiting for a run that*') {
                if ($say -like '*test game is running*' -or -not $leftSince) { $leftSince = Get-Date }
                if (((Get-Date) - $leftSince).TotalMinutes -gt 3) { throw "not testing: no test is going, but it wasn't put back ($say). Clean up as in AGENTS.md" }
            }
            if ($say -ne $told) { $told = $say; Write-Host "run $($turn.run): $say" }
            if ((Get-Date) -gt $until) { throw "not testing: no turn within $Wait minutes" }
            Start-Sleep 2
        }
    } finally { if (-not $go) { Remove-Item $turn.file -ErrorAction SilentlyContinue } }
    $env:H3VR2_TEST_TURN = $turn.file
    Write-Host "run $($turn.run): our turn"
    [pscustomobject]@{ Own = $true; Run = $turn.run; file = $turn.file }
}

function Exit-TestQueue($Turn, [switch]$CutOff) {
    if (-not $Turn -or -not (Test-Path $Turn.file)) { return }
    if ($CutOff) { Use-QueueLock { $t = [IO.File]::ReadAllText($Turn.file) | ConvertFrom-Json; $t.state = 'cut off'; Save-Turn $t } }
    if (-not $Turn.Own) { return }
    $env:H3VR2_TEST_TURN = $null
    Use-QueueLock { if (([IO.File]::ReadAllText($Turn.file) | ConvertFrom-Json).state -ne 'cut off') { Remove-Item $Turn.file } }
}
