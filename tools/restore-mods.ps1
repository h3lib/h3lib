# Puts the user's own mods back after a test run: removes the test mods and restores Modloader,
# Mods, modr.cfg and the loader's copy (files\h3mp2_sl2) from test-backup\pre-test, which holds the
# user's installed mods (MODR 0.2.3, Sandbox Vendo 0.1.3, Cursed, H3MP2).
# Usage: .\restore-mods.ps1 [-Remove <mod id> ...]   (default removes every test mod id below)

param(
    [string[]]$Remove = @('hellocs', 'sandboxvendocs', 'modrcs', 'apptest', 'tweakr', 'timr', 'tunr', 'h3dump', 'testautohub', 'testfreecam')
)

$ErrorActionPreference = 'Stop'
if (Get-Process venture-runtime -ErrorAction SilentlyContinue) { throw "the game is running; wait for it to exit" }
$app = Get-ChildItem "$env:LOCALAPPDATA\Venture\data\users\*\com.rustltd.h3vr2@*" -Directory | Select-Object -First 1
$md = Join-Path $app.FullName 'external\ModData\com.rustltd.h3vr2'
$sl2 = Join-Path $app.FullName 'files\h3mp2_sl2'
$bk = Join-Path $PSScriptRoot '..\test-backup\pre-test'
if (-not (Test-Path $bk)) { throw "no backup at $bk" }

foreach ($id in $Remove) {
    Remove-Item -Recurse -Force "$md\Mods\$id", "$md\Modloader\early_mods\lib$id.so", "$sl2\early_mods\lib$id.so" -ErrorAction SilentlyContinue
}
Remove-Item "$md\apptest.cfg", "$md\testr.cfg", "$md\demo.cfg", "$md\tweakr.cfg", "$md\timr.cfg", "$md\testfreecam-*" -ErrorAction SilentlyContinue
Copy-Item "$bk\Modloader\*" "$md\Modloader" -Recurse -Force
Copy-Item "$bk\Mods\*" "$md\Mods" -Recurse -Force
Copy-Item "$bk\modr.cfg" "$md\modr.cfg" -Force
Copy-Item "$bk\h3mp2_sl2\*" $sl2 -Recurse -Force

"early_mods: " + ((Get-ChildItem "$md\Modloader\early_mods").Name -join ', ')
"Mods: " + ((Get-ChildItem "$md\Mods" -Directory).Name -join ', ')
