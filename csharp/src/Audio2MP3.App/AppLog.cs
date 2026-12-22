using System.IO;
using System.Text;

namespace Audio2MP3;

public sealed class LogLine
{
    public LogLine(DateTime time, string text, bool isError)
    {
        Time = time;
        Text = text;
        IsError = isError;
    }

    public DateTime Time { get; }
    public string Text { get; }
    public bool IsError { get; }
    public string Display => $"{Time:HH:mm:ss}  {Text}";
}

/// <summary>Log file in %AppData%\Audio2MP3\log.txt, rotated to log.old.txt at 1 MB.</summary>
public static class AppLog
{
    private const long MaxBytes = 1_000_000;
    private static readonly object Gate = new();

    public static string FilePath { get; } = Path.Combine(AppSettings.Folder, "log.txt");

    public static event Action<LogLine>? Written;

    public static void RotateIfLarge()
    {
        try
        {
            var info = new FileInfo(FilePath);
            if (info.Exists && info.Length > MaxBytes)
                File.Move(FilePath, Path.Combine(AppSettings.Folder, "log.old.txt"), overwrite: true);
        }
        catch { }
    }

    public static void Write(string text, bool isError = false)
    {
        var line = new LogLine(DateTime.Now, text, isError);
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(AppSettings.Folder);
                File.AppendAllText(FilePath,
                    $"{line.Time:yyyy-MM-dd HH:mm:ss}  {(isError ? "ERROR " : "")}{text}{Environment.NewLine}", Encoding.UTF8);
            }
            catch { /* logging must never break a conversion */ }
        }
        Written?.Invoke(line);
    }
}
