# Changelog

Versionen står i `src/Audio2MP3.App/Audio2MP3.App.csproj` (`<Version>`) og vises i programmets bund og under "Om".
Ved ny kode: 1) ret `<Version>` (x.y.**z** = rettelser, x.**y**.0 = nyt, **x**.0.0 = stort skift), 2) skriv her, 3) commit, 4) `git tag vX.Y.Z`, 5) publicér + `.\install.ps1`.

## 1.1.1 — 2026-12-22
- Freeware-markering: "Freeware – uden reklamer" i bunden og under "Om". `LICENSE` tilføjet (ingen reklamer, ingen sporing, gratis).

## 1.1.0 — 2026-12-22
- **Fortryd sidste kørsel:** flytter de MP3-filer, sidste kørsel oprettede, til papirkurven (kan gendannes derfra). Filer du har ændret eller slettet siden, røres ikke. Overskrevne filer kan ikke gendannes (det siges i dialogen). Knappen huskes også efter genstart (`%AppData%\Audio2MP3\lastrun.json`). Efter fortryd står filerne som "Venter" og kan konverteres igen.
- Selvtest udvidet (31 prøver).

## 1.0.0 — 2026-12-21
- Første C#/WPF-version, afløser Python-udgaven.
- Ingen sort ffmpeg-vindue og intet fokus-tyveri.
- Flere mapper kan vælges på én gang; drag & drop og Send til.
- Tags og coverbillede bevares; overskriver aldrig uden at spørge; stop-knap; log.
- Sprog da/en/de/no, mørkt/lyst tema, 2 filer ad gangen som standard.
