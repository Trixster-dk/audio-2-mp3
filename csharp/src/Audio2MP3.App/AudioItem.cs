using System.Globalization;
using System.IO;
using Audio2MP3.Core;

namespace Audio2MP3;

/// <summary>A list row: the engine's BatchItem plus the texts the grid shows.</summary>
public sealed class AudioItem : BatchItem
{
    public AudioItem(string source, string? relativeDir, long sizeBytes) : base(source, relativeDir, sizeBytes) { }

    public string Name => Path.GetFileName(Source);
    public string Ext => Path.GetExtension(Source).TrimStart('.').ToUpperInvariant();
    public string SizeText => FormatSize(SizeBytes);
    public string FolderPath => Path.GetDirectoryName(Source) ?? "";

    public string StatusText => State switch
    {
        ItemState.Converting => Loc.Instance.F("st_converting", (int)Math.Round(Progress * 100)),
        ItemState.Done => Loc.Instance["st_done"],
        ItemState.Skipped => Loc.Instance["st_skipped"],
        ItemState.Failed => Loc.Instance["st_failed"] + ": " + ErrorText(brief: true),
        ItemState.Cancelled => Loc.Instance["st_cancelled"],
        _ => Loc.Instance["st_waiting"],
    };

    /// <summary>Tooltip: full error text, or where the MP3 ended up.</summary>
    public string? StatusDetail => State switch
    {
        ItemState.Failed => ErrorText(brief: false),
        ItemState.Done or ItemState.Skipped => OutputPath,
        _ => null,
    };

    public string ErrorText(bool brief)
    {
        var headline = ErrorCode switch
        {
            ErrorCode.NoAudio => Loc.Instance["err_noaudio"],
            ErrorCode.Unreadable => Loc.Instance["err_unreadable"],
            ErrorCode.EncodeFailed => Loc.Instance["err_encode"],
            ErrorCode.OutputExists => Loc.Instance["err_exists"],
            _ => Loc.Instance["err_io"],
        };
        if (brief || string.IsNullOrWhiteSpace(Error) || ErrorCode == ErrorCode.NoAudio) return headline;
        return headline + "\n" + Error;
    }

    protected override void OnPropertyChanged(string? name)
    {
        base.OnPropertyChanged(name);
        if (name is nameof(State) or nameof(Progress) or nameof(ErrorCode) or nameof(Error) or nameof(OutputPath))
        {
            base.OnPropertyChanged(nameof(StatusText));
            base.OnPropertyChanged(nameof(StatusDetail));
        }
    }

    public void RefreshLanguage() => base.OnPropertyChanged(nameof(StatusText));

    public static string FormatSize(long bytes)
    {
        var c = CultureInfo.CurrentCulture;
        return bytes switch
        {
            >= 1L << 30 => (bytes / (double)(1L << 30)).ToString("0.00", c) + " GB",
            >= 1L << 20 => (bytes / (double)(1L << 20)).ToString("0.0", c) + " MB",
            >= 1L << 10 => (bytes / (double)(1L << 10)).ToString("0", c) + " KB",
            _ => bytes + " B",
        };
    }
}
