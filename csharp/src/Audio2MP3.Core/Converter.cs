using System.Globalization;

namespace Audio2MP3.Core;

public static class Converter
{
    public static readonly string[] Qualities = { "128k", "192k", "256k", "320k", "V0", "V2" };

    /// <summary>
    /// The ffmpeg command line. Audio stream and (optional) cover picture are picked by index;
    /// real video tracks are never mapped. Output goes to a .part file, hence "-f mp3".
    /// </summary>
    public static List<string> BuildArgs(string input, string partOutput, ProbeResult probe, string quality)
    {
        var args = new List<string>
        {
            "-hide_banner", "-nostdin", "-y", "-loglevel", "error",
            "-i", FfmpegTools.ToToolPath(input),
            "-map", $"0:{probe.AudioStreamIndex}",
        };
        if (probe.CoverStreamIndex is int cover) { args.Add("-map"); args.Add($"0:{cover}"); }

        args.AddRange(new[]
        {
            "-map_metadata", "0",
            // container leftovers from M4A/MP4 sources that would only clutter the ID3 tag
            "-metadata", "major_brand=", "-metadata", "minor_version=", "-metadata", "compatible_brands=",
            "-c:a", "libmp3lame",
        });

        if (quality.StartsWith('V'))
        {
            args.Add("-q:a");
            args.Add(quality[1..]);
        }
        else
        {
            args.Add("-b:a");
            args.Add(quality);
        }

        if (probe.CoverStreamIndex != null)
        {
            // mjpeg and png can be copied as-is; anything else is converted to jpeg
            var copy = probe.CoverCodec is "mjpeg" or "png";
            args.AddRange(copy ? new[] { "-c:v", "copy" } : new[] { "-c:v", "mjpeg", "-q:v", "2" });
            args.AddRange(new[] { "-disposition:v", "attached_pic" });
        }

        args.AddRange(new[]
        {
            "-id3v2_version", "3", "-write_id3v1", "1",
            "-progress", "pipe:1", "-nostats",
            "-f", "mp3",
            FfmpegTools.ToToolPath(partOutput),
        });
        return args;
    }

    /// <summary>Converts one file. Throws ConversionException on failure, OperationCanceledException on cancel.</summary>
    public static async Task ConvertAsync(
        FfmpegTools tools,
        BatchItem item,
        string output,
        string quality,
        bool overwrite,
        Action<double>? progress,
        CancellationToken ct)
    {
        if (!Qualities.Contains(quality)) quality = "320k";

        var probe = await Prober.ProbeAsync(tools, item.Source, ct).ConfigureAwait(false);
        item.Probe = probe;

        var part = output + ".part";
        try
        {
            var args = BuildArgs(item.Source, part, probe, quality);
            var result = await ProcessRunner.RunAsync(tools.Ffmpeg, args, line =>
            {
                // "out_time_us=1234567" -> fraction of the known duration
                const string key = "out_time_us=";
                if (probe.DurationSeconds > 0 && line.StartsWith(key, StringComparison.Ordinal) &&
                    long.TryParse(line.AsSpan(key.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var us))
                {
                    progress?.Invoke(Math.Clamp(us / 1_000_000.0 / probe.DurationSeconds, 0, 0.99));
                }
            }, lowPriority: true, ct).ConfigureAwait(false);

            if (result.ExitCode != 0)
                throw new ConversionException(ErrorCode.EncodeFailed, Prober.Tail(result.Stderr));

            var info = new FileInfo(part);
            if (!info.Exists || info.Length == 0)
                throw new ConversionException(ErrorCode.EncodeFailed, "empty output");

            try
            {
                File.Move(part, output, overwrite);
            }
            catch (IOException) when (!overwrite && File.Exists(output))
            {
                throw new ConversionException(ErrorCode.OutputExists, output);
            }
            item.OutputBytes = new FileInfo(output).Length;
        }
        catch (ConversionException) { throw; }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ConversionException(ErrorCode.Io, ex.Message);
        }
        finally
        {
            try { if (File.Exists(part)) File.Delete(part); } catch { }
        }
    }
}
