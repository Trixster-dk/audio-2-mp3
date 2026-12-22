using System.Diagnostics;
using System.Text;

namespace Audio2MP3.Core;

public readonly record struct ProcessResult(int ExitCode, string Stdout, string Stderr);

/// <summary>
/// Runs a console tool completely hidden (no window, no focus stealing).
/// Arguments go through ArgumentList so spaces, &amp;, parentheses and non-ASCII characters are safe.
/// </summary>
public static class ProcessRunner
{
    public static async Task<ProcessResult> RunAsync(
        string exe,
        IEnumerable<string> args,
        Action<string>? onStdoutLine,
        bool lowPriority,
        CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var process = new Process { StartInfo = psi };
        process.Start();
        if (lowPriority)
        {
            try { process.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { /* already exited */ }
        }
        try { process.StandardInput.Close(); } catch { }

        // Killing the whole tree on cancel; the awaits below then finish normally.
        using var registration = ct.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
        });

        var stdout = new StringBuilder();
        var outTask = Task.Run(async () =>
        {
            string? line;
            while ((line = await process.StandardOutput.ReadLineAsync().ConfigureAwait(false)) != null)
            {
                if (onStdoutLine != null) onStdoutLine(line);
                else stdout.AppendLine(line);
            }
        });
        var errTask = process.StandardError.ReadToEndAsync();

        await process.WaitForExitAsync().ConfigureAwait(false);
        await Task.WhenAll(outTask, errTask).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();

        return new ProcessResult(process.ExitCode, stdout.ToString(), errTask.Result);
    }
}
