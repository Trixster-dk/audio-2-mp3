namespace Audio2MP3.Core;

/// <summary>The single list of input formats used by the file picker, folder scan and UI chips.</summary>
public static class Formats
{
    public static readonly string[] Extensions =
    {
        ".m4a", ".flac", ".wav", ".ogg", ".wma", ".aac", ".opus", ".webm",
        ".mp4", ".mkv", ".avi", ".aiff", ".aif", ".ac3", ".amr", ".mp2", ".mka",
    };

    private static readonly HashSet<string> Set = new(Extensions, StringComparer.OrdinalIgnoreCase);

    public static bool IsSupported(string path) => Set.Contains(Path.GetExtension(path));

    /// <summary>Pattern for the Windows file dialog, e.g. "*.m4a;*.flac".</summary>
    public static string DialogPattern => string.Join(";", Extensions.Select(e => "*" + e));
}
