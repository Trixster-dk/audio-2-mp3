namespace Audio2MP3.Core;

/// <summary>Locations of ffmpeg.exe and ffprobe.exe.</summary>
public sealed class FfmpegTools
{
    public string Ffmpeg { get; }
    public string Ffprobe { get; }

    public FfmpegTools(string ffmpeg, string ffprobe)
    {
        Ffmpeg = ffmpeg;
        Ffprobe = ffprobe;
    }

    /// <summary>
    /// Looks for ffmpeg in this order: the configured path, next to the program,
    /// C:\ffmpeg\bin, then every folder in PATH. ffprobe must sit in the same folder
    /// (or be found in PATH).
    /// </summary>
    public static FfmpegTools? Locate(string? configuredPath = null)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            candidates.Add(Directory.Exists(configuredPath)
                ? Path.Combine(configuredPath, "ffmpeg.exe")
                : configuredPath);
        }
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe"));
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "ffmpeg", "ffmpeg.exe"));
        candidates.Add(@"C:\ffmpeg\bin\ffmpeg.exe");
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            var d = dir.Trim().Trim('"');
            if (d.Length > 0) candidates.Add(Path.Combine(d, "ffmpeg.exe"));
        }

        foreach (var ffmpeg in candidates)
        {
            try
            {
                if (!File.Exists(ffmpeg)) continue;
                var probe = Path.Combine(Path.GetDirectoryName(ffmpeg)!, "ffprobe.exe");
                if (!File.Exists(probe)) probe = FindInPath("ffprobe.exe") ?? "";
                if (probe.Length > 0) return new FfmpegTools(ffmpeg, probe);
            }
            catch (ArgumentException) { /* malformed PATH entry */ }
        }
        return null;
    }

    private static string? FindInPath(string file)
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            try
            {
                var p = Path.Combine(dir.Trim().Trim('"'), file);
                if (File.Exists(p)) return p;
            }
            catch (ArgumentException) { }
        }
        return null;
    }

    /// <summary>First line of "ffmpeg -version", for the About box.</summary>
    public async Task<string> GetVersionAsync()
    {
        try
        {
            var r = await ProcessRunner.RunAsync(Ffmpeg, new[] { "-version" }, null, false, CancellationToken.None);
            return r.Stdout.Split('\n', 2)[0].Trim();
        }
        catch
        {
            return Ffmpeg;
        }
    }

    /// <summary>Adds the \\?\ prefix to very long absolute paths so ffmpeg can open them.</summary>
    public static string ToToolPath(string path)
    {
        if (path.Length >= 248 && !path.StartsWith(@"\\", StringComparison.Ordinal))
            return @"\\?\" + path;
        return path;
    }
}
