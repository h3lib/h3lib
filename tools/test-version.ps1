# One test run on another game version than tools\test-run.ps1 uses, on the simulator. Needs Holster (D:\Holster) with its mod loader in that copy.
# It copies the data folder to test-backup\version-aside first and puts it back at the end. If the run was cut off, run it with -Restore.
# It waits in line first if another session is testing (test-queue.ps1); -Who says which session this is. Without -Run it takes the next free number.
#   -About 'why this run'   shown in the small window (test-window.ps1)      -NoWindow   leaves it out
#   -NoFreecam              without the window to fly around the game (freecam.ps1): for runs that measure the frame rate
#   -Game 200609-...        the game's folder       -Run 180            number of the log: test-backup\run180.log
#   -Install <qmod>,...     mods for the run; the ones the user has there are left out      -Cfg 'only=hands'   apptest.cfg
#   -StopOn 'text'          ends the run            -Keep h3dump.json   files to take out of ModData, to test-backup\run180-<name>
#   -Files @{'h3mp2.cfg'='mode=off'}   settings of other mods; always this one with H3MP2, or it goes online
#   -Folders D:\x\h3rt      copied into ModData for the run     -Backup <folder>   where test-backup is, from another worktree
param([string]$Game = '200609-29392968997050072', [int]$Run, [string[]]$Install = @(), [string]$Cfg, [string]$StopOn = '[AppTest] app test done',
    [string[]]$Keep = @(), [hashtable]$Files = @{}, [int]$Limit = 300, [switch]$Restore, [string]$About, [switch]$NoWindow, [string]$Who = 'H3Lib', [switch]$NoFreecam,
    [string[]]$Folders = @(), [string]$Backup = "$PSScriptRoot\..\test-backup")
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\test-lock.ps1"
. "$PSScriptRoot\test-window.ps1"
if (-not $About) { $About = "Game $($Game.Split('-')[0]). " + $(if ($Cfg) { "Settings: $Cfg" } else { 'The whole suite' }) }
if (-not $Restore) { $turn = Enter-TestQueue $Who $About -Run $Run; $Run = $turn.Run }
$began = $ended = $false
try {
if (Get-Process *venture*, Holster -ErrorAction SilentlyContinue) { 'Venture or Holster is open; not testing'; return }
$name = "com.rustltd.h3vr2@$Game"; $data = (Get-Item "$env:LOCALAPPDATA\Venture\data\users\*\$name").FullName
$backup = (Resolve-Path $Backup).Path; $aside = "$backup\version-aside"; $venture = "$env:LOCALAPPDATA\Venture"
$history = "$env:LOCALAPPDATA\Holster\history"
# external\Android is left out everywhere: it holds a link to the game's own big file, which deleting or mirroring would destroy.
$parts = 'external\ModData', 'external-data', 'files', 'cache', 'code_cache', 'shared_prefs'

function Get-State($root) {
    foreach ($p in $parts) {
        if (Test-Path "$root\$p") { Get-ChildItem "$root\$p" -Recurse -File -Force | ForEach-Object { $_.FullName.Substring($root.Length) + ' ' + (Get-FileHash $_.FullName).Hash } }
    }
}
function Restore-Data {
    for ($i = 0; $i -lt 20 -and (Get-Process venture-runtime -ErrorAction SilentlyContinue); $i++) { Start-Sleep 1 }
    if (Get-Process venture-runtime -ErrorAction SilentlyContinue) { 'NOT PUT BACK: the game is still running. Later: test-version.ps1 -Restore'; return }
    if (-not (Test-Path "$aside\complete")) { 'NOT PUT BACK: the copy is not complete, so the run never started'; return }
    foreach ($p in $parts) {
        if (Test-Path "$data\$p") {
            if (Get-ChildItem "$data\$p" -Recurse -Force | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) { "NOT PUT BACK: there is a link in $p"; return }
            Remove-Item "$data\$p" -Recurse -Force -Confirm:$false
        }
        if (Test-Path "$aside\data\$p") { New-Item -ItemType Directory -Force (Split-Path "$data\$p") | Out-Null; Copy-Item "$aside\data\$p" "$data\$p" -Recurse -Force }
    }
    Copy-Item "$aside\venture\*.json" $venture -Force
    Get-ChildItem $history -Directory | Where-Object { $_.Name -like "$name-*" } | Remove-Item -Recurse -Force -Confirm:$false
    Get-ChildItem "$aside\history" -Directory -ErrorAction SilentlyContinue | Copy-Item -Destination $history -Recurse -Force
    $same = -not (Compare-Object @('x'; Get-State $data) @('x'; Get-State "$aside\data"))
    "the data folder is as before: $same"
    "the game's big file is there: $(Test-Path "$data\external\Android\obb\com.rustltd.h3vr2\footlong.base.hdog")"
    if ($same) { Remove-Item $aside -Recurse -Force -Confirm:$false }
}

if ($Restore) { Restore-Data; return }
if (Test-Path $aside) { "a run was cut off: use -Restore first"; return }
New-Item -ItemType Directory "$aside\data", "$aside\venture", "$aside\history" | Out-Null
foreach ($p in $parts) { if (Test-Path "$data\$p") { New-Item -ItemType Directory -Force (Split-Path "$aside\data\$p") | Out-Null; Copy-Item "$data\$p" "$aside\data\$p" -Recurse -Force } }
Copy-Item "$venture\*.json" "$aside\venture"
Get-ChildItem $history -Directory | Where-Object { $_.Name -like "$name-*" } | Copy-Item -Destination "$aside\history" -Recurse
if (Compare-Object @('x'; Get-State $data) @('x'; Get-State "$aside\data")) { Remove-Item $aside -Recurse -Force -Confirm:$false; 'could not copy the data folder; not testing'; return }
Set-Content "$aside\complete" 'yes'
$log = "$backup\run$Run.log"
if ($turn.Own -and -not $NoWindow) { Start-TestWindow $log "H3VR2 test run $Run" "${Who}: $About" $Limit $StopOn }
$began = $true

try {
    $md = "$data\external\ModData\com.rustltd.h3vr2"
    if (Test-Path "$data\external\ModData") { Remove-Item "$data\external\ModData" -Recurse -Force -Confirm:$false }
    $env:DOTNET_NOLOGO = 1
    if (-not $NoFreecam) { $Install += 'D:\H3VR2\csharp\freecam\build\testfreecam.qmod' }
    foreach ($q in $Install) { D:\dotnet\dotnet.exe D:\Holster\src\Holster.Cli\bin\Debug\net10.0\holster.dll install $q --data $name | Select-String '^Done' | ForEach-Object Line }
    if ($Cfg) { ($Cfg -split ';') | Set-Content "$md\apptest.cfg" -Encoding ascii }

    foreach ($f in $Folders) { Copy-Item $f "$md\$(Split-Path $f -Leaf)" -Recurse }
    foreach ($f in $Files.Keys) { ($Files[$f] -split ';') | Set-Content "$md\$f" -Encoding ascii }

    $sim = Get-ChildItem 'C:\Program Files\MetaXRSimulator' -Directory | Sort-Object Name -Descending | Select-Object -First 1
    $env:XR_RUNTIME_JSON = Join-Path $sim.FullName 'meta_openxr_simulator.json'
    $env:XR_API_LAYER_PATH = 'D:\germAIne\venture-xrsim-fix'
    $env:XR_ENABLE_API_LAYERS = 'XR_APILAYER_TOM_venture_xrsim_fix'
    $env:VENTURE_PC_AUDIO = '1'
    . "$PSScriptRoot\quiet-window.ps1"
    $p = Start-Process "$backup\venture\venture-runtime.exe" -NoNewWindow -PassThru -RedirectStandardOutput "$log.stdout.txt" -RedirectStandardError "$log.stderr.txt" `
        -ArgumentList '--game', "`"D:\Venture Games\com.rustltd.h3vr2\$Game`"", '--package', 'com.rustltd.h3vr2', '--no-leaderboard-writes', '--run-seconds', $Limit, '--log', "`"$log`""
    if (-not $NoFreecam) { . D:\H3VR2\tools\freecam.ps1; Start-Freecam $md -Installed }
    $tries = 0; $chosen = $found = $false; $start = Get-Date
    while (-not $p.HasExited) {
        Start-Sleep -Milliseconds 300
        $all = Get-CimInstance Win32_Process -Filter "name='venture-runtime.exe' or name='MetaXRSimulator.exe'"
        $child = ($all | Where-Object ParentProcessId -eq $p.Id | Select-Object -First 1).ProcessId
        if ($child) {
            if ($tries -lt 40 -and -not $chosen) { $tries++; $chosen = Set-Speaker $child 'Digital Audio (S/PDIF)' }
            foreach ($s in $all | Where-Object ParentProcessId -eq $child) { Move-ToSecondDesktop $s.ProcessId | Out-Null }
        }
        if ((Test-Path $log) -and (Select-String -Path $log -SimpleMatch $StopOn -Quiet)) {
            $found = $true; "found '$StopOn' after {0:N0} s" -f ((Get-Date) - $start).TotalSeconds
            Start-Sleep 1; Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue; $p.WaitForExit(); break
        }
    }
    if (-not $found) { "'$StopOn' never appeared" }
    for ($i = 0; $i -lt 20 -and (Get-Process venture-runtime -ErrorAction SilentlyContinue); $i++) { Start-Sleep 1 }
    foreach ($k in $Keep) { if (Test-Path "$md\$k") { Copy-Item "$md\$k" "$backup\run$Run-$k" -Force; "kept run$Run-$k" } }
    Get-ChildItem "$md\apptest-*.png" -ErrorAction SilentlyContinue | ForEach-Object { Copy-Item $_.FullName "$backup\run$Run$($_.Name.Substring(7))" -Force }
}
finally {
    Set-TestStatus $log 'Putting the data folder back'
    if (-not $NoFreecam) { . D:\H3VR2\tools\freecam.ps1; Stop-Freecam $md }
    $back = @(Restore-Data)
    $back
    $good = $back -contains 'the data folder is as before: True' -and $back -contains "the game's big file is there: True"
    Stop-TestWindow $log $good $(if ($good) { 'The save, mods and settings are as before.' } else { $back -join '. ' })
    $ended = $good
}
}
finally { if ($turn) { Exit-TestQueue $turn -CutOff:($began -and -not $ended) } }
