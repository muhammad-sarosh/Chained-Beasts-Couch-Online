$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (Get-Process ChainedBeasts -ErrorAction SilentlyContinue) { throw 'Game already running' }
& "$PSScriptRoot\Backup.ps1"
& "$PSScriptRoot\Build.ps1" -Smoke
Copy-Item ChainedBeasts.CouchOnline.Test.dll Smoke\BepInEx\plugins\ChainedBeasts.CouchOnline.dll
$env:CB_SMOKE = 'mute'
$env:TMP = $env:TEMP = $PSScriptRoot
$game = Start-Process -FilePath "$PSScriptRoot\Smoke\ChainedBeasts.exe" -WorkingDirectory "$PSScriptRoot\Smoke" -ArgumentList '-noaudio -monitor 2 -screen-fullscreen 0 -screen-width 960 -screen-height 540 -logFile player.log' -PassThru
$game.Id

