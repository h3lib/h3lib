# One full test run: installs the test mods, starts the game on the simulator, waits for the test mod to finish, prints
# failures, then puts the player's save, mods and settings back and says whether they match the backup.
# Needs tools\run-sim-test.ps1's setup and the backups in test-backup (pre-test, cfg-before-tweakr).
#   -Run 156                      number of the log and pictures: test-backup\run156*
#   -Cfg 'damage=on'              apptest.cfg, lines split by ";"      -Press 'MODR|Cursed'   opens an app and clicks
#   -Extra <mod folder>,...       more mods to install                 -Without modrcs,...    mods to leave out
#   -Show 'text'                  also print passed checks with it     -Limit 220             seconds at most
param([int]$Run, [string]$Show, [string]$Press, [string[]]$Extra = @(), [string]$Cfg, [string[]]$Without = @(), [int]$Limit = 220)
if (Get-Process *venture* -ErrorAction SilentlyContinue) { "Venture is open; not testing"; return }
$a = Get-ChildItem "$env:LOCALAPPDATA\Venture\data\users\*\com.rustltd.h3vr2@*" -Directory | Select-Object -First 1; $md = "$($a.FullName)\external\ModData\com.rustltd.h3vr2"
function Hashes($files) { $files | Get-FileHash | ForEach-Object Hash }
$x = Compare-Object (Hashes (Get-ChildItem "$md\*.cfg")) (Hashes (Get-ChildItem "D:\H3VR2\test-backup\cfg-before-tweakr\*.cfg"))
if ($x) { "settings changed since the backup; not testing"; return }
if ($Cfg) { ($Cfg -split ";") | Set-Content "$md\apptest.cfg" -Encoding ascii }
if ($Press) { "press=$Press" | Set-Content "$md\apptest.cfg" -Encoding ascii }
D:\H3VR2\tools\run-sim-test.ps1 -Log "D:\H3VR2\test-backup\run$Run.log" -Seconds $Limit -Install (@("D:\H3VR2\tools\test-autohub", "D:\H3VR2\csharp\apptest") + $Extra) -Remove $Without -StopOn '[AppTest] app test done' -StopDelay 1 -Quiet
Get-Content "D:\H3VR2\test-backup\run$Run.log" -Encoding UTF8 | Select-String -CaseSensitive "Fatal signal|Exit code: 1|\[AppTest\] (FAILED|app test|ok: ($Show))| [EW] \[AppTest" | Select-Object -First 50 | ForEach-Object { $_.Line.Substring(0, [Math]::Min(300, $_.Line.Length)) }
for ($i = 0; $i -lt 10 -and (Get-Process venture-runtime -ErrorAction SilentlyContinue); $i++) { Start-Sleep 1 }
if ($Cfg) { Remove-Item "$md\apptest.cfg" -ErrorAction SilentlyContinue }
Get-ChildItem "$md\apptest-*.png" | ForEach-Object { Move-Item $_.FullName ("D:\H3VR2\test-backup\run$Run" + $_.Name.Substring(7)) -Force }
D:\H3VR2\tools\restore-mods.ps1
if ($Extra) { D:\H3VR2\tools\restore-mods.ps1 -Remove @($Extra | ForEach-Object { (Get-Content "$_\mod.json" -Raw | ConvertFrom-Json).id }) | Out-Null }
foreach ($d in 'Modloader','Mods') { $x = Compare-Object (Hashes (Get-ChildItem "$md\$d" -Recurse -File)) (Hashes (Get-ChildItem "D:\H3VR2\test-backup\pre-test\$d" -Recurse -File)); "$d matches backup: $($null -eq $x)" }
foreach ($f in 'cursed','h3mp2','modr') { "$f.cfg same: " + ((Hashes (Get-Item "$md\$f.cfg")) -eq (Hashes (Get-Item "D:\H3VR2\test-backup\cfg-before-tweakr\$f.cfg"))) }
