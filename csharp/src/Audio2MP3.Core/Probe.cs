using System.Globalization;
using System.Text.Json;

namespace Audio2MP3.Core;

/// <summary>What ffprobe found, reduced to what the conversion needs.</summary>
public sealed record ProbeResult(
    double DurationSeconds,
    int AudioStreamIndex,
    int AudioOrdinal,        // 1-based position among the audio streams
    int AudioCount,
    string AudioCodec,
    string? AudioLanguage,
    int? CoverStreamIndex,
    string? CoverCodec);

public static class Prober
{
    public static async Task<ProbeResult> ProbeAsync(FfmpegTools tools, string path, CancellationToken ct)
    {
        var args = new[]
        {
            "-v", "error", "-print_format", "json", "-show_streams", "-show_format",
            FfmpegTools.ToToolPath(path),
        };
        var result = await ProcessRunner.RunAsync(tools.Ffprobe, args, null, false, ct).ConfigureAwait(false);
        if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(result.Stdout))
            throw new ConversionException(ErrorCode.Unreadable, Tail(result.Stderr));

        try
        {
            return Parse(result.Stdout);
        }
        catch (JsonException ex)
        {
            throw new ConversionException(ErrorCode.Unreadable, ex.Message);
        }
    }

    public static ProbeResult Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        double duration = 0;
        if (root.TryGetProperty("format", out var fmt) && fmt.TryGetProperty("duration", out var d))
            double.TryParse(d.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out duration);

        var audio = new List<(int Index, string Codec, string? Lang, bool IsDefault, double Dur)>();
        (int Index, string Codec)? cover = null;

        if (root.TryGetProperty("streams", out var streams))
        {
            foreach (var s in streams.EnumerateArray())
            {
                var type = s.TryGetProperty("codec_type", out var t) ? t.GetString() : null;
                var index = s.GetProperty("index").GetInt32();
                var codec = s.TryGetProperty("codec_name", out var c) ? c.GetString() ?? "?" : "?";
                var disp = s.TryGetProperty("disposition", out var dp) ? dp : default;
                bool Flag(string name) =>
                    disp.ValueKind == JsonValueKind.Object && disp.TryGetProperty(name, out var v) && v.GetInt32() == 1;

                if (type == "audio")
                {
                    string? lang = null;
                    if (s.TryGetProperty("tags", out var tags) && tags.TryGetProperty("language", out var l))
                        lang = l.GetString();
                    double sd = 0;
                    if (s.TryGetProperty("duration", out var sdur))
                        double.TryParse(sdur.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out sd);
                    audio.Add((index, codec, lang, Flag("default"), sd));
                }
                else if (type == "video" && Flag("attached_pic") && cover == null)
                {
                    cover = (index, codec);   // only real cover pictures, never an actual video track
                }
            }
        }

        if (audio.Count == 0)
            throw new ConversionException(ErrorCode.NoAudio, "no audio stream");

        // Prefer the stream flagged default, otherwise the first one.
        var chosenPos = audio.FindIndex(a => a.IsDefault);
        if (chosenPos < 0) chosenPos = 0;
        var chosen = audio[chosenPos];
        if (duration <= 0) duration = chosen.Dur;

        return new ProbeResult(
            duration, chosen.Index, chosenPos + 1, audio.Count, chosen.Codec,
            string.IsNullOrWhiteSpace(chosen.Lang) || chosen.Lang == "und" ? null : chosen.Lang,
            cover?.Index, cover?.Codec);
    }

    internal static string Tail(string text, int maxLines = 4, int maxChars = 500)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var tail = string.Join(" | ", lines.TakeLast(maxLines));
        return tail.Length > maxChars ? tail[^maxChars..] : tail;
    }
}
