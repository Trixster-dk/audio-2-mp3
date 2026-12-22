# Audio 2 MP3

**Freeware** — free to use, **no ads, no tracking, no registration**. Converts audio (and the sound of video files) to MP3. See [LICENSE](LICENSE).

There are two versions in this repository:

| | Folder | For | Status |
|---|---|---|---|
| **C# / .NET 8 (recommended)** | [`csharp/`](csharp) | Windows. A normal program (`Audio2MP3.exe`), start it from the Start menu. | **Current** — v1.1.1 |
| Python / Tkinter | [`python/`](python) | Anyone with Python 3, any OS. | Older, kept for reference — v1.1.1 |

## Why the C# version is recommended
- No black ffmpeg window popping up and stealing focus while converting.
- Pick several folders at once (e.g. only `2020\08` and `2020\09`), drag & drop, "Send to".
- Keeps tags and cover art, never overwrites files, stop button, log, **undo last run** (files go to the Recycle Bin).
- One self-contained `.exe` — no Python or .NET installation needed.
- Languages: Danish, English, German, Norwegian. Dark/light theme.

Download the ready-made `Audio2MP3-x.y.z-win-x64.zip` from the **Releases** page (or build it yourself, see [`csharp/README.md`](csharp/README.md)).

## ffmpeg
Both versions use **ffmpeg**, which is **not included** (separate program, https://ffmpeg.org). Install it and make sure `ffmpeg` and `ffprobe` can be found (the C# version also finds `C:\ffmpeg\bin` and lets you pick the file).

## License
Freeware, see [LICENSE](LICENSE). Not for sale, no ads, provided as is.
