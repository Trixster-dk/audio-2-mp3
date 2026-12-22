namespace Audio2MP3.Core;

public enum OutputMode { SameFolder, OtherFolder }
public enum ExistingPolicy { Skip, Rename, Overwrite }

public sealed class BatchOptions
{
    public OutputMode Mode { get; set; } = OutputMode.SameFolder;
    public string OutputFolder { get; set; } = "";
    public bool KeepStructure { get; set; }
    public ExistingPolicy Existing { get; set; } = ExistingPolicy.Skip;
    public string Quality { get; set; } = "320k";
    public int Parallel { get; set; } = 1;
}

public sealed record OutputPlan(string Path, OutputAction Action);

public static class OutputPlanner
{
    /// <summary>
    /// Decides the target file for every item, without touching the disk.
    /// A name is "taken" when the file exists (then the policy decides) or when another
    /// file in the same batch already got it (then the later file is always renamed).
    /// </summary>
    public static List<OutputPlan> PlanAll(IReadOnlyList<BatchItem> items, BatchOptions options)
    {
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var plans = new List<OutputPlan>(items.Count);
        foreach (var item in items) plans.Add(PlanOne(item, options, reserved));
        return plans;
    }

    private static OutputPlan PlanOne(BatchItem item, BatchOptions options, HashSet<string> reserved)
    {
        string dir;
        if (options.Mode == OutputMode.SameFolder)
        {
            dir = Path.GetDirectoryName(item.Source) ?? "";
        }
        else
        {
            dir = options.OutputFolder;
            if (options.KeepStructure && !string.IsNullOrEmpty(item.RelativeDir))
                dir = Path.Combine(dir, item.RelativeDir);
        }

        var stem = Path.GetFileNameWithoutExtension(item.Source);
        var candidate = Path.Combine(dir, stem + ".mp3");
        var action = OutputAction.Convert;

        if (reserved.Contains(candidate))
        {
            candidate = NextFree(dir, stem, reserved);
            action = OutputAction.Rename;
        }
        else if (File.Exists(candidate))
        {
            switch (options.Existing)
            {
                case ExistingPolicy.Skip:
                    return new OutputPlan(candidate, OutputAction.Skip);
                case ExistingPolicy.Overwrite:
                    action = OutputAction.Overwrite;
                    break;
                default:
                    candidate = NextFree(dir, stem, reserved);
                    action = OutputAction.Rename;
                    break;
            }
        }

        reserved.Add(candidate);
        return new OutputPlan(candidate, action);
    }

    private static string NextFree(string dir, string stem, HashSet<string> reserved)
    {
        for (var n = 1; ; n++)
        {
            var c = Path.Combine(dir, $"{stem} ({n}).mp3");
            if (!reserved.Contains(c) && !File.Exists(c)) return c;
        }
    }
}
