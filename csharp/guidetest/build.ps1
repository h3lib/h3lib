# Builds build\shared\guidetest.qmod. Usage: .\build.ps1 [-Ndk <path to NDK>]
param([string]$Ndk = $env:ANDROID_NDK_HOME)
python "$PSScriptRoot\..\..\tools\check_guide.py" --mod "$PSScriptRoot\src\guide"
if ($LASTEXITCODE -ne 0) { throw 'the examples could not be taken out of the guide' }
# The guide's sounds.
New-Item -ItemType Directory -Force "$PSScriptRoot\sounds" | Out-Null
foreach ($s in 'ding', 'hum') { Copy-Item "$PSScriptRoot\..\apptest\sounds\ding.wav" "$PSScriptRoot\sounds\$s.wav" }
& "$PSScriptRoot\..\H3Lib\build-mod.ps1" -ModDir $PSScriptRoot -Ndk $Ndk -Shared
