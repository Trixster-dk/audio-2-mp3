using System.IO;
using System.Text.Json;

namespace Audio2MP3;

/// <summary>Settings in %AppData%\Audio2MP3\settings.json.</summary>
public sealed class AppSettings
{
    public string Language { get; set; } = Loc.DetectSystemLanguage();
    public string Theme { get; set; } = "dark";
    public string Quality { get; set; } = "320k";
    public string OutputMode { get; set; } = "same";      // same | other
    public string OutputFolder { get; set; } = "";
    public bool KeepStructure { get; set; }
    public string Existing { get; set; } = "skip";         // skip | rename | overwrite
    public int Parallel { get; set; } = 2;
    public bool IncludeSubfolders { get; set; } = true;
    public string FfmpegPath { get; set; } = "";
    public bool LogVisible { get; set; }
    public double WindowWidth { get; set; } = 1020;
    public double WindowHeight { get; set; } = 800;

    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Audio2MP3");

    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch { /* a broken settings file must never stop the program */ }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* ignore, settings are a convenience */ }
    }
}
