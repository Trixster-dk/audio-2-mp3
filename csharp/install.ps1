# Installerer Audio2MP3 for den aktuelle bruger (ingen administrator nødvendig):
#   kopierer exe til %LOCALAPPDATA%\Programs\Audio2MP3 og laver en Startmenu-genvej,
#   så "Audio2mp3" kan søges frem. Fjernes igen med uninstall.ps1.
$ErrorAction = 'Stop'
$src = Join-Path $PSScriptRoot 'dist\Audio2MP3.exe'
if (-not (Test-Path $src)) { throw "Mangler $src - kør først: dotnet publish src/Audio2MP3.App -p:PublishSingleFile=true -p:PublishProfile=win-x64" }
$dir = Join-Path $env:LOCALAPPDATA 'Programs\Audio2MP3'
New-Item -ItemType Directory -Force $dir | Out-Null
Get-Process Audio2MP3 -ErrorAction SilentlyContinue | Stop-Process -Force
Copy-Item $src (Join-Path $dir 'Audio2MP3.exe') -Force
$lnk = Join-Path ([Environment]::GetFolderPath('Programs')) 'Audio2MP3 (Audio til MP3).lnk'
$sh = New-Object -ComObject WScript.Shell
$s = $sh.CreateShortcut($lnk)
$s.TargetPath = Join-Path $dir 'Audio2MP3.exe'
$s.WorkingDirectory = $dir
$s.Description = 'Konverter lyd til MP3'
$s.Save()
Write-Host "Installeret: $dir`nGenvej: $lnk"
