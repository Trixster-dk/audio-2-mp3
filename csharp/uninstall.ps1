Get-Process Audio2MP3 -ErrorAction SilentlyContinue | Stop-Process -Force
Remove-Item (Join-Path $env:LOCALAPPDATA 'Programs\Audio2MP3') -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path ([Environment]::GetFolderPath('Programs')) 'Audio2MP3 (Audio til MP3).lnk') -Force -ErrorAction SilentlyContinue
Write-Host 'Fjernet. Indstillinger og log ligger stadig i %AppData%\Audio2MP3 (slet mappen hvis du vil have dem væk).'
