# Audio2MP3

**Freeware** — gratis, uden reklamer, uden sporing og uden registrering. Se [`../LICENSE`](../LICENSE).

Windows-program (C# / .NET 8 / WPF) der konverterer lyd til MP3 via ffmpeg. Afløser Python-versionen `C:\Python_work\Audio 2 mp3`.

* Ingen sort ffmpeg-vindue, ingen fokus-tyveri (ffmpeg startes skjult, ingen modal dialog til sidst — kun taskbar-blink og statuslinje).
* Vælg flere mapper på én gang (fx `2020\08` og `2020\09`), træk filer/mapper ind, eller højreklik → Send til.
* Bevarer tags og coverbillede, vælger standard-lydsporet i video/MKV, overskriver aldrig uden at spørge, kan stoppes og kan fortrydes (sidste kørsel → papirkurven).
* Sprog: da / en / de / no. Tema: mørk / lys. Log: `%AppData%\Audio2MP3\log.txt`.

## Byg og installér
```powershell
dotnet publish src/Audio2MP3.App -p:PublishProfile=win-x64   # -> dist\Audio2MP3.exe (selvstændig, ingen .NET nødvendig)
dotnet run --project tests/Audio2MP3.SelfTest                 # headless test (ffmpeg kræves)
.\install.ps1                                                 # Startmenu-genvej "Audio2MP3 (Audio til MP3)"
```
ffmpeg følger **ikke** med (eget program, https://ffmpeg.org) — installér det selv. Det findes automatisk (ved siden af exe, `ffmpeg\`, `C:\ffmpeg\bin`, PATH) eller vælges i programmet.
Plan og afgrænsning: `PLAN.md`.
