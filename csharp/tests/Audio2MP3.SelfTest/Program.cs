// Headless self-test for the conversion engine. Generates its own media with ffmpeg in a temp
// folder, runs the real BatchRunner and checks results with ffprobe. Exit code 0 = all passed.
// Run:  dotnet run --project tests/Audio2MP3.SelfTest

using System.Diagnostics;
using System.Text.Json;
using Audio2MP3.Core;

var tools = FfmpegTools.Locate();
if (tools == null) { Console.WriteLine("ffmpeg not found"); return 2; }

var root = Path.Combine(Path.GetTempPath(), "audio2mp3-selftest-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(root);
var passed = 0;
var failed = 0;

void Check(string name, bool ok, string? detail = null)
{
    if (ok) passed++; else failed++;
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}{(ok || detail == null ? "" : "  -> " + detail)}");
}

async Task Ff(params string[] args)
{
    var r = await ProcessRunner.RunAsync(tools.Ffmpeg, new[] { "-y", "-loglevel", "error" }.Concat(args), null, false, default);
    if (r.ExitCode != 0) throw new Exception("ffmpeg failed: " + r.Stderr);
}

async Task<JsonElement> Probe(string file)
{
    var r = await ProcessRunner.RunAsync(tools.Ffprobe,
        new[] { "-v", "error", "-print_format", "json", "-show_streams", "-show_format", file }, null, false, default);
    return JsonDocument.Parse(r.Stdout).RootElement.Clone();
}

string Tag(JsonElement probe, string key)
{
    if (probe.GetProperty("format").TryGetProperty("tags", out var tags))
        foreach (var p in tags.EnumerateObject())
            if (p.Name.Equals(key, StringComparison.OrdinalIgnoreCase)) return p.Value.GetString() ?? "";
    return "";
}

BatchItem Item(string path, string? rel = null) => new(path, rel, new FileInfo(path).Length);

async Task<(BatchSummary Summary, List<LogEvent> Log)> Run(List<BatchItem> items, BatchOptions? o = null, CancellationToken ct = default)
{
    var log = new List<LogEvent>();
    var s = await BatchRunner.RunAsync(tools, items, o ?? new BatchOptions(), _ => { }, e => { lock (log) log.Add(e); }, ct);
    return (s, log);
}

try
{
    // ---------- media ----------
    var media = Path.Combine(root, "media");
    Directory.CreateDirectory(media);
    var cover = Path.Combine(media, "cover.jpg");
    await Ff("-f", "lavfi", "-i", "color=c=red:s=300x300:d=1", "-frames:v", "1", cover);
    var flac = Path.Combine(media, "tæst & (1) [x].flac");
    await Ff("-f", "lavfi", "-i", "sine=frequency=440:duration=3", "-i", cover, "-map", "0:a", "-map", "1:v",
        "-c:a", "flac", "-c:v", "mjpeg", "-disposition:v", "attached_pic",
        "-metadata", "artist=Test Artist æøå", "-metadata", "title=Sang & (1)", "-metadata", "album=Album", flac);
    var m4a = Path.Combine(media, "test.m4a");
    await Ff("-f", "lavfi", "-i", "sine=frequency=550:duration=3", "-i", cover, "-map", "0:a", "-map", "1:v",
        "-c:a", "aac", "-c:v", "mjpeg", "-disposition:v", "attached_pic", "-metadata", "artist=M4A Artist", m4a);
    var mkv = Path.Combine(media, "multi.mkv");
    await Ff("-f", "lavfi", "-i", "testsrc=d=3:s=160x120:r=10", "-f", "lavfi", "-i", "sine=frequency=300:duration=3",
        "-f", "lavfi", "-i", "sine=frequency=900:duration=3", "-map", "0:v", "-map", "1:a", "-map", "2:a",
        "-c:v", "libx264", "-c:a", "aac", "-disposition:a:0", "0", "-disposition:a:1", "default",
        "-metadata:s:a:1", "language=eng", "-metadata", "title=MKV title", mkv);
    var videoOnly = Path.Combine(media, "videoonly.mp4");
    await Ff("-f", "lavfi", "-i", "testsrc=d=2:s=160x120:r=10", "-c:v", "libx264", videoOnly);
    var hires = Path.Combine(media, "hires 96k 24bit 5.1.flac");
    await Ff("-f", "lavfi", "-i", "sine=frequency=440:duration=3", "-ac", "6", "-ar", "96000", "-sample_fmt", "s32", "-c:a", "flac", hires);
    var garbage = Path.Combine(media, "garbage.flac");
    await File.WriteAllBytesAsync(garbage, Enumerable.Range(0, 4000).Select(i => (byte)(i * 31)).ToArray());

    // ---------- probe ----------
    var pm = await Prober.ProbeAsync(tools, mkv, default);
    Check("probe: mkv picks the default audio track (2 of 2)", pm.AudioOrdinal == 2 && pm.AudioCount == 2 && pm.AudioLanguage == "eng", pm.ToString());
    Check("probe: mkv video track is not treated as cover", pm.CoverStreamIndex == null);
    var pf = await Prober.ProbeAsync(tools, flac, default);
    Check("probe: flac cover found", pf.CoverStreamIndex != null && pf.CoverCodec == "mjpeg");
    try { await Prober.ProbeAsync(tools, videoOnly, default); Check("probe: video-only is rejected", false); }
    catch (ConversionException ex) { Check("probe: video-only is rejected", ex.Code == ErrorCode.NoAudio); }

    // ---------- convert: tags, cover, tracks, hi-res ----------
    var outDir = Path.Combine(root, "out1");
    var items = new List<BatchItem> { Item(flac), Item(m4a), Item(mkv), Item(videoOnly), Item(hires), Item(garbage) };
    var o1 = new BatchOptions { Mode = OutputMode.OtherFolder, OutputFolder = outDir, Quality = "320k" };
    var (s1, log1) = await Run(items, o1);
    Check("batch: 4 converted, 2 failed", s1.Converted == 4 && s1.Failed == 2, s1.ToString());
    Check("batch: video-only -> NoAudio", items[3].ErrorCode == ErrorCode.NoAudio);
    Check("batch: garbage file fails with a message, no output left",
        items[5].State == ItemState.Failed && items[5].ErrorCode is ErrorCode.Unreadable or ErrorCode.EncodeFailed
        && !string.IsNullOrEmpty(items[5].Error) && !File.Exists(items[5].OutputPath!), items[5].ErrorCode + " " + items[5].Error);

    var mp3Flac = await Probe(items[0].OutputPath!);
    Check("flac: output name keeps special characters", Path.GetFileName(items[0].OutputPath) == "tæst & (1) [x].mp3");
    Check("flac: tags kept (artist/title/album)",
        Tag(mp3Flac, "artist") == "Test Artist æøå" && Tag(mp3Flac, "title") == "Sang & (1)" && Tag(mp3Flac, "album") == "Album");
    Check("flac: cover kept", mp3Flac.GetProperty("streams").EnumerateArray().Any(s => s.GetProperty("codec_type").GetString() == "video"));
    Check("flac: 320k", mp3Flac.GetProperty("format").GetProperty("bit_rate").GetString() is { } br && Math.Abs(int.Parse(br) - 320000) < 12000);
    var mp3M4a = await Probe(items[1].OutputPath!);
    Check("m4a: tag kept, container junk removed", Tag(mp3M4a, "artist") == "M4A Artist" && Tag(mp3M4a, "major_brand") == "");
    var mp3Mkv = await Probe(items[2].OutputPath!);
    Check("mkv: output is audio only, title kept",
        mp3Mkv.GetProperty("streams").GetArrayLength() == 1 && Tag(mp3Mkv, "title") == "MKV title");
    var mp3Hi = await Probe(items[4].OutputPath!);
    var hs = mp3Hi.GetProperty("streams")[0];
    Check("hi-res 96k/24bit/5.1 -> stereo mp3 <= 48k",
        hs.GetProperty("channels").GetInt32() <= 2 && int.Parse(hs.GetProperty("sample_rate").GetString()!) <= 48000,
        hs.ToString());
    Check("no .part files left", !Directory.EnumerateFiles(root, "*.part", SearchOption.AllDirectories).Any());
    Check("originals untouched", File.Exists(flac) && File.Exists(m4a) && File.Exists(mkv));

    // ---------- existing-file policies ----------
    var again = new List<BatchItem> { Item(flac), Item(m4a) };
    var (s2, _) = await Run(again, o1);
    Check("policy skip: nothing overwritten", s2.Skipped == 2 && s2.Converted == 0);
    var stampBefore = File.GetLastWriteTimeUtc(items[0].OutputPath!);
    o1.Existing = ExistingPolicy.Rename;
    var (s3, _) = await Run(new List<BatchItem> { Item(flac) }, o1);
    Check("policy rename: ' (1)' created, original kept",
        s3.Converted == 1 && File.Exists(Path.Combine(outDir, "tæst & (1) [x] (1).mp3")) && File.GetLastWriteTimeUtc(items[0].OutputPath!) == stampBefore);
    o1.Existing = ExistingPolicy.Overwrite;
    await Task.Delay(1100);
    var (s4, _) = await Run(new List<BatchItem> { Item(flac) }, o1);
    Check("policy overwrite: replaced", s4.Converted == 1 && File.GetLastWriteTimeUtc(items[0].OutputPath!) > stampBefore);

    // ---------- same name twice in one batch ----------
    var dupDir = Path.Combine(root, "dup");
    Directory.CreateDirectory(dupDir);
    var d1 = Path.Combine(dupDir, "song.flac"); var d2 = Path.Combine(dupDir, "song.m4a");
    File.Copy(flac, d1); File.Copy(m4a, d2);
    var (s5, _) = await Run(new List<BatchItem> { Item(d1), Item(d2) });
    Check("same stem in one batch: both kept",
        s5.Converted == 2 && File.Exists(Path.Combine(dupDir, "song.mp3")) && File.Exists(Path.Combine(dupDir, "song (1).mp3")));

    // ---------- scanner ----------
    var year = Path.Combine(root, "2020");
    Directory.CreateDirectory(Path.Combine(year, "08", "cd2")); Directory.CreateDirectory(Path.Combine(year, "09")); Directory.CreateDirectory(Path.Combine(year, "empty"));
    File.Copy(m4a, Path.Combine(year, "08", "10 b.m4a")); File.Copy(m4a, Path.Combine(year, "08", "2 a.m4a"));
    File.Copy(m4a, Path.Combine(year, "08", "cd2", "c.m4a")); File.Copy(m4a, Path.Combine(year, "09", "d.m4a"));
    File.WriteAllText(Path.Combine(year, "09", "notes.txt"), "x"); File.WriteAllText(Path.Combine(year, "09", "._d.m4a"), "x");
    var sc = FileScanner.Scan(new[] { Path.Combine(year, "08"), Path.Combine(year, "09"), year, Path.Combine(year, "09", "notes.txt") }, true, Array.Empty<string>());
    Check("scan: 08 + 09 + parent year -> 4 files, no duplicates in list", sc.Files.Count == 4 && sc.Duplicates == 4 && sc.Unsupported == 1,
        $"files={sc.Files.Count} dups={sc.Duplicates} unsup={sc.Unsupported}");
    Check("scan: natural sort (2 before 10)", sc.Files.Select(f => Path.GetFileName(f.FullPath)).Take(2).SequenceEqual(new[] { "2 a.m4a", "10 b.m4a" }));
    var sc2 = FileScanner.Scan(new[] { year }, false, Array.Empty<string>());
    Check("scan: subfolders off -> only top level (none here), empty folder reported", sc2.Files.Count == 0 && sc2.EmptyFolders.Count == 1);
    var keep = new BatchOptions { Mode = OutputMode.OtherFolder, OutputFolder = Path.Combine(root, "mirror"), KeepStructure = true };
    var plans = OutputPlanner.PlanAll(sc.Files.Select(f => new BatchItem(f.FullPath, f.RelativeDir, f.SizeBytes)).ToList(), keep);
    Check("keep structure: mirror\\08\\cd2\\c.mp3 planned",
        plans.Any(p => p.Path == Path.Combine(root, "mirror", "08", "cd2", "c.mp3")), string.Join(" ; ", plans.Select(p => p.Path)));

    // ---------- long path ----------
    var longDir = Path.Combine(root, new string('a', 60), new string('b', 60), new string('c', 60), new string('d', 60));
    Directory.CreateDirectory(longDir);
    var longSrc = Path.Combine(longDir, "long path song.flac");
    File.Copy(flac, longSrc);
    var (s6, l6) = await Run(new List<BatchItem> { Item(longSrc) });
    Check($"long path ({longSrc.Length} chars)", s6.Converted == 1, l6.LastOrDefault(e => e.Item?.Error != null)?.Item?.Error);

    // ---------- cancel ----------
    var big = Path.Combine(media, "big.flac");
    await Ff("-f", "lavfi", "-i", "sine=frequency=330:duration=1800", "-c:a", "flac", big);
    using var cts = new CancellationTokenSource();
    var bigItem = Item(big);
    var run = Run(new List<BatchItem> { bigItem }, new BatchOptions { Mode = OutputMode.OtherFolder, OutputFolder = Path.Combine(root, "cancel") }, cts.Token);
    await Task.Delay(1500);
    var sw = Stopwatch.StartNew();
    cts.Cancel();
    var (s7, _) = await run;
    Check("cancel: stops fast and cleans up", sw.ElapsedMilliseconds < 3000 && bigItem.State == ItemState.Cancelled && s7.WasCancelled &&
        !Directory.EnumerateFiles(root, "*.part", SearchOption.AllDirectories).Any() && !File.Exists(bigItem.OutputPath!), $"{sw.ElapsedMilliseconds} ms, state={bigItem.State}");

    // ---------- parallel ----------
    var par = Enumerable.Range(0, 6).Select(i => { var p = Path.Combine(media, $"par{i}.flac"); File.Copy(flac, p); return p; }).ToList();
    var (s8, _) = await Run(par.Select(p => Item(p)).ToList(), new BatchOptions { Mode = OutputMode.OtherFolder, OutputFolder = Path.Combine(root, "par"), Parallel = 3 });
    Check("parallel x3: 6 converted", s8.Converted == 6);

    // ---------- undo last run ----------
    var undoItems = par.Take(3).Select(p => Item(p)).ToList();
    var undoOut = Path.Combine(root, "undo");
    var (s9, _) = await Run(undoItems, new BatchOptions { Mode = OutputMode.OtherFolder, OutputFolder = undoOut, Parallel = 2 });
    var rec = UndoRun.Build(undoItems);
    Check("undo: record lists the 3 created files", s9.Converted == 3 && rec?.Created.Count == 3 && rec.Overwritten == 0);
    var recFile = Path.Combine(root, "lastrun.json");
    UndoRun.Save(rec, recFile);
    var rec2 = UndoRun.Load(recFile);
    Check("undo: record survives save/load", rec2?.Created.Count == 3 && rec2.Created[0].Path == rec!.Created[0].Path);
    File.AppendAllText(rec2!.Created[0].Path, "edited");                 // user changed one file
    File.Delete(rec2.Created[1].Path);                                   // user removed another
    var deleted = new List<string>();
    var ur = UndoRun.Apply(rec2, deleted.Add);
    Check("undo: untouched removed, edited kept, missing counted",
        ur.Removed == 1 && ur.Changed == 1 && ur.Missing == 1 && deleted.Count == 1 && File.Exists(rec2.Created[0].Path));
    var ow = Item(par[0]);
    ow.State = ItemState.Done; ow.Action = OutputAction.Overwrite; ow.OutputPath = rec2.Created[0].Path;
    Check("undo: overwritten files are counted, not removed", UndoRun.Build(new[] { ow }) == null);
}
catch (Exception ex)
{
    failed++;
    Console.WriteLine("FAIL  unexpected exception: " + ex);
}
finally
{
    try { Directory.Delete(root, true); } catch { Console.WriteLine("(temp folder left: " + root + ")"); }
}

Console.WriteLine($"\n{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
