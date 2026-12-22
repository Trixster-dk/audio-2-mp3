namespace Audio2MP3.Core;

public enum LogKind { BatchStart, ItemStart, ItemDone, ItemSkipped, ItemFailed, ItemCancelled, BatchEnd }

public sealed record BatchPlanInfo(int Total, int ToConvert, int Skipped, int Renamed, int Overwritten);

public sealed record BatchSummary(int Converted, int Skipped, int Failed, bool WasCancelled, string? FirstOutputFolder);

/// <summary>Language-neutral log event; the UI turns it into a localized line.</summary>
public sealed record LogEvent(
    LogKind Kind,
    BatchItem? Item = null,
    BatchPlanInfo? Plan = null,
    BatchSummary? Summary = null,
    string? Quality = null);

public static class BatchRunner
{
    public static async Task<BatchSummary> RunAsync(
        FfmpegTools tools,
        IReadOnlyList<BatchItem> items,
        BatchOptions options,
        Action<double> overall,
        Action<LogEvent> log,
        CancellationToken ct)
    {
        var plans = OutputPlanner.PlanAll(items, options);
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            item.Reset();
            item.Number = i + 1;
            item.OutputPath = plans[i].Path;
            item.Action = plans[i].Action;
            if (plans[i].Action == OutputAction.Skip) item.State = ItemState.Skipped;
        }

        var info = new BatchPlanInfo(
            items.Count,
            plans.Count(p => p.Action != OutputAction.Skip),
            plans.Count(p => p.Action == OutputAction.Skip),
            plans.Count(p => p.Action == OutputAction.Rename),
            plans.Count(p => p.Action == OutputAction.Overwrite));
        log(new LogEvent(LogKind.BatchStart, Plan: info, Quality: options.Quality));
        foreach (var skipped in items.Where(i => i.State == ItemState.Skipped))
            log(new LogEvent(LogKind.ItemSkipped, skipped));

        var gate = new object();
        void ReportOverall()
        {
            double sum = 0;
            lock (gate)
            {
                foreach (var it in items)
                {
                    sum += it.State switch
                    {
                        ItemState.Done or ItemState.Skipped or ItemState.Failed => 1.0,
                        ItemState.Converting => it.Progress,
                        _ => 0.0,
                    };
                }
            }
            overall(items.Count == 0 ? 0 : sum / items.Count);
        }

        ReportOverall();
        using var semaphore = new SemaphoreSlim(Math.Clamp(options.Parallel, 1, 4));
        var work = items.Where(i => i.State == ItemState.Waiting).Select(async item =>
        {
            try { await semaphore.WaitAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
            try
            {
                if (ct.IsCancellationRequested) return;
                await RunOne(tools, item, options, ReportOverall, log, ct).ConfigureAwait(false);
            }
            finally { semaphore.Release(); }
        }).ToList();
        await Task.WhenAll(work).ConfigureAwait(false);

        var summary = new BatchSummary(
            items.Count(i => i.State == ItemState.Done),
            items.Count(i => i.State == ItemState.Skipped),
            items.Count(i => i.State == ItemState.Failed),
            ct.IsCancellationRequested,
            items.Where(i => i.State == ItemState.Done).Select(i => Path.GetDirectoryName(i.OutputPath)).FirstOrDefault());
        ReportOverall();
        log(new LogEvent(LogKind.BatchEnd, Summary: summary));
        return summary;
    }

    private static async Task RunOne(
        FfmpegTools tools, BatchItem item, BatchOptions options,
        Action reportOverall, Action<LogEvent> log, CancellationToken ct)
    {
        item.State = ItemState.Converting;
        item.Progress = 0;
        log(new LogEvent(LogKind.ItemStart, item));
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(item.OutputPath)!);
            await Converter.ConvertAsync(
                tools, item, item.OutputPath!, options.Quality,
                overwrite: item.Action == OutputAction.Overwrite,
                progress: p => { item.Progress = p; reportOverall(); },
                ct).ConfigureAwait(false);
            item.Progress = 1;
            item.State = ItemState.Done;
            log(new LogEvent(LogKind.ItemDone, item));
        }
        catch (OperationCanceledException)
        {
            item.State = ItemState.Cancelled;
            log(new LogEvent(LogKind.ItemCancelled, item));
        }
        catch (ConversionException ex)
        {
            item.ErrorCode = ex.Code;
            item.Error = ex.Message;
            item.State = ItemState.Failed;
            log(new LogEvent(LogKind.ItemFailed, item));
        }
        catch (Exception ex)
        {
            item.ErrorCode = ErrorCode.Io;
            item.Error = ex.Message;
            item.State = ItemState.Failed;
            log(new LogEvent(LogKind.ItemFailed, item));
        }
        reportOverall();
    }
}
