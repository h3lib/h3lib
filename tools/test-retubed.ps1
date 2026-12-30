# Runs H3Lib and mods in RETUBED on PC, on Meta XR Simulator (or without a headset, -NoHeadset), without the game's sounds, and puts its save and plugins back. Stands in the test queue.
#   .\csharp\h3lib-pc\build.ps1; .\tools\test-retubed.ps1 -Mods D:\H3VR2-Mods\tunr\build\shared\tunr.qmod -Until '1 mods run' -After 20
# -Cfg 'press=TUNR|!grab bolt' goes into apptest.cfg. The mods' files, also pictures, end up in settings-after of the run's folder.
# -Package: the zip to test, installed by RETUBED's own Mods page code, instead of h3lib-pc\bin\H3Lib. The mods then go in plugins itself, as players do it.
# -AsInstalled: what the user has installed, as it is. -Mods then come on top, in plugins, and are taken away after it.
# -Files: a folder whose contents go into the mods' data folder (ModData.Folder) for this test.
# -Until: a text in BepInEx's log that ends the test, -After so many seconds later. -Limit: seconds at most.
param([string[]]$Mods = @(), [string]$Until = 'ready: game', [int]$After = 20, [int]$Limit = 240, [string]$Who = 'H3Lib', [string]$About = 'H3Lib in RETUBED',
    [string]$App = 'D:\RETUBED\app', [string[]]$Options = @('--hub'), [string]$Cfg = '', [switch]$NoHeadset, [string]$Package, [switch]$AsInstalled, [string]$Files)
$ErrorActionPreference = 'Stop'
$tools = $PSScriptRoot
if ($Files) { $Files = (Resolve-Path $Files).Path }   # the test runs in another folder
D:\H3VR2\tools\test-queue.ps1 -Who $Who -About $About -Limit $Limit -StopOn $Until {
    param($Run)
    $data = "$App\recompdata"; $plugins = "$data\mods\BepInEx\plugins"; $bep = "$data\mods\BepInEx\LogOutput.log"
    $save = "$env:USERPROFILE\AppData\LocalLow\RETUBED\RETUBED"; $keep = "D:\H3VR2\test-backup\retubed\run$Run"
    if (Get-Process RETUBED -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$data\game\*" }) { throw 'RETUBED''s game is running' }
    function Get-Sums($folder) { if (Test-Path $folder) { Get-ChildItem $folder -Recurse -File | ForEach-Object { "$($_.FullName.Substring($folder.Length)) $((Get-FileHash $_.FullName).Hash)" } } }
    New-Item -ItemType Directory -Force $keep | Out-Null
    if (Test-Path $save) { Copy-Item $save "$keep\save" -Recurse }
    $saveBefore = @(Get-Sums $save); $pluginsBefore = @(Get-Sums $plugins)
    $ours = "$plugins\H3LibTest"; $settings = "$data\mods\BepInEx\config\H3Lib"; $settingsBefore = "$keep\settings"
    if (Test-Path $ours) { throw "$ours is left from another run" }
    $installed = "$plugins\H3Lib"; $aside = "$keep\H3Lib"   # the user's own: BepInEx takes one of a kind
    try {
        if ((Test-Path $installed) -and -not $AsInstalled) { Move-Item $installed $aside }
        if ($Package) {
            Copy-Item "$data\mods\mods.json" "$keep\mods.json"
            $env:PYTHONDONTWRITEBYTECODE = '1'
            python -c "import sys; sys.path.insert(0, sys.argv[1]); import modman; print(modman.install(sys.argv[2], sys.argv[3]))" "$App\app\converter\recomp\release" $data (Resolve-Path $Package).Path
        }
        elseif (-not $AsInstalled) {
            New-Item -ItemType Directory $ours | Out-Null
            Copy-Item "$tools\..\csharp\h3lib-pc\bin\H3Lib\*" $ours -Recurse
        }
        foreach ($m in $Mods) { Copy-Item $m $(if ($Package -or $AsInstalled) { $plugins } else { $ours }) }
        if (Test-Path $settings) { Move-Item $settings $settingsBefore; Copy-Item $settingsBefore $settings -Recurse } else { New-Item -ItemType Directory $settings | Out-Null }
        if ($Files) { Copy-Item "$Files\*" $settings -Recurse -Force }
        [IO.File]::WriteAllText("$settings\apptest.cfg", $Cfg.Replace(';', "`n") + "`n")
        Remove-Item $bep -ErrorAction SilentlyContinue
        if ($NoHeadset) { $Options += '--desktop' }
        else { $env:XR_RUNTIME_JSON = (Get-ChildItem 'C:\Program Files\MetaXRSimulator\*\meta_openxr_simulator.json' | Sort-Object FullName | Select-Object -Last 1).FullName }
        . D:\H3VR2\tools\quiet-window.ps1
        $simulators = @(Get-Process MetaXRSimulator -ErrorAction SilentlyContinue | ForEach-Object Id)   # not ours
        $began = Get-Date
        $python = Start-Process python -ArgumentList (@("`"$tools\start-retubed.py`"", "`"$App`"") + $Options) -PassThru -NoNewWindow -RedirectStandardOutput "$keep\start.txt" -RedirectStandardError "$keep\start-errors.txt"
        $seen = $null
        while (((Get-Date) - $began).TotalSeconds -lt $Limit) {
            Start-Sleep 1
            foreach ($w in @(Get-Process RETUBED -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$data\game\*" }) + @(Get-Process MetaXRSimulator -ErrorAction SilentlyContinue | Where-Object { $_.Id -notin $simulators })) { try { Move-ToSecondDesktop $w.Id | Out-Null } catch { } }
            if ($python.HasExited) { 'the game stopped by itself'; break }
            if (-not $seen -and (Test-Path $bep) -and (Select-String -Path $bep -SimpleMatch $Until -Quiet)) { $seen = Get-Date; "seen after $([int]($seen - $began).TotalSeconds) s: $Until" }
            if ($seen -and ((Get-Date) - $seen).TotalSeconds -ge $After) { break }
        }
        if (-not $seen) { "never seen: $Until" }
    }
    finally {
        Get-Process RETUBED -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$data\game\*" } | Stop-Process -Force
        Get-Process MetaXRSimulator -ErrorAction SilentlyContinue | Where-Object { $_.Id -notin $simulators } | Stop-Process -Force
        Start-Sleep 3
        if (Test-Path $bep) { Copy-Item $bep "$keep\bepinex.log" }
        Get-ChildItem "$data\game\logs", "$data\logs\game" -Filter 'player_*.log' -ErrorAction SilentlyContinue | Where-Object LastWriteTime -gt $began | Copy-Item -Destination $keep
        if (Test-Path $ours) { Remove-Item $ours -Recurse -Force }
        if ($Package -or $AsInstalled) {
            foreach ($m in $Mods) { Remove-Item "$plugins\$(Split-Path $m -Leaf)" -ErrorAction SilentlyContinue }
            if ($Package -and (Test-Path "$plugins\H3Lib-H3Lib")) { Remove-Item "$plugins\H3Lib-H3Lib" -Recurse -Force }
            if (Test-Path "$keep\mods.json") { Copy-Item "$keep\mods.json" "$data\mods\mods.json" -Force }
        }
        if (Test-Path $aside) { Move-Item $aside $installed }
        if (Test-Path $settings) { Move-Item $settings "$keep\settings-after" }
        if (Test-Path $settingsBefore) { Move-Item $settingsBefore $settings }
        # Only the files that changed.
        if (Test-Path $save) {
            Get-ChildItem $save -Recurse -File | Where-Object { -not (Test-Path "$keep\save$($_.FullName.Substring($save.Length))") } | Remove-Item -Force
            if (Test-Path "$keep\save") {
                Get-ChildItem "$keep\save" -Recurse -File | ForEach-Object {
                    $to = $save + $_.FullName.Substring("$keep\save".Length)
                    if (-not (Test-Path $to) -or (Get-FileHash $to).Hash -ne (Get-FileHash $_.FullName).Hash) { Copy-Item $_.FullName $to -Force }
                }
            }
        }
        "save is as before: $(-not (Compare-Object $saveBefore @(Get-Sums $save)))"
        "plugins are the same: $(-not (Compare-Object $pluginsBefore @(Get-Sums $plugins)))"
        "logs: $keep"
    }
}
