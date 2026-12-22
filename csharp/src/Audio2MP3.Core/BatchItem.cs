using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Audio2MP3.Core;

public enum ItemState { Waiting, Converting, Done, Skipped, Failed, Cancelled }

public enum ErrorCode { None, NoAudio, Unreadable, EncodeFailed, OutputExists, Io }

public enum OutputAction { Convert, Skip, Rename, Overwrite }

public sealed class ConversionException : Exception
{
    public ErrorCode Code { get; }
    public ConversionException(ErrorCode code, string detail) : base(detail) => Code = code;
}

/// <summary>One file in the list. Raises PropertyChanged so the UI can show live status.</summary>
public class BatchItem : INotifyPropertyChanged
{
    private ItemState _state;
    private double _progress;
    private string? _outputPath;
    private string? _error;
    private ErrorCode _errorCode;
    private OutputAction _action;
    private long _outputBytes;
    private ProbeResult? _probe;

    public BatchItem(string source, string? relativeDir, long sizeBytes)
    {
        Source = source;
        RelativeDir = relativeDir;
        SizeBytes = sizeBytes;
    }

    public string Source { get; }
    /// <summary>Folder path relative to the chosen root folder (including the root's own name); null for loose files.</summary>
    public string? RelativeDir { get; }
    public long SizeBytes { get; }
    /// <summary>1-based position in the current run, for log lines.</summary>
    public int Number { get; set; }

    public ItemState State { get => _state; set => Set(ref _state, value); }
    public double Progress
    {
        get => _progress;
        set { if (Math.Abs(value - _progress) >= 0.005 || value is 0 or 1) Set(ref _progress, value); }
    }
    public string? OutputPath { get => _outputPath; set => Set(ref _outputPath, value); }
    public string? Error { get => _error; set => Set(ref _error, value); }
    public ErrorCode ErrorCode { get => _errorCode; set => Set(ref _errorCode, value); }
    public OutputAction Action { get => _action; set => Set(ref _action, value); }
    public long OutputBytes { get => _outputBytes; set => Set(ref _outputBytes, value); }
    public ProbeResult? Probe { get => _probe; set => Set(ref _probe, value); }

    public void Reset()
    {
        State = ItemState.Waiting;
        Progress = 0;
        Error = null;
        ErrorCode = ErrorCode.None;
        OutputBytes = 0;
        Probe = null;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged(string? name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(name);
    }
}
