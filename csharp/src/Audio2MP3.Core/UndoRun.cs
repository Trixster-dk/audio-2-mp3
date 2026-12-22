using System.Text.Json;

namespace Audio2MP3.Core;

/// <summary>One MP3 created by the last run. Length/time are used to detect that the user changed the file afterwards.</summary>
public sealed record UndoEntry(string Path, long Length, DateTime WriteUtc);

/// <summary>What the last run created. Overwritten files cannot be restored, so they are only counted.</summary>
public sealed class UndoRecord
{
    public DateTime Time { get; set; } = DateTime.Now;
    public List<UndoEntry> Created { get; set; } = new();
    public int Overwritten { get; set; }
}

public sealed record UndoResult(int Removed, int Changed, int Missing, HashSet<string> RemovedPaths);

public static class UndoRun
{
    /// <summary>Builds the record from a finished run; null when nothing was created.</summary>
    public static UndoRecord? Build(IEnumerable<BatchItem> items)
    {
        var record = new UndoRecord();
        foreach (var item in items)
        {
            if (item.State != ItemState.Done || item.OutputPath is not { } path) continue;
            if (item.Action == OutputAction.Overwrite) { record.Overwritten++; continue; }
            var info = new FileInfo(path);
            if (!info.Exists) continue;
            record.Created.Add(new UndoEntry(path, info.Length, info.LastWriteTimeUtc));
        }
        return record.Created.Count > 0 ? record : null;
    }

    /// <summary>Removes the created files (via <paramref name="delete"/>, e.g. the recycle bin) — but only those still untouched.</summary>
    public static UndoResult Apply(UndoRecord record, Action<string> delete)
    {
        int removed = 0, changed = 0, missing = 0;
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in record.Created)
        {
            var info = new FileInfo(entry.Path);
            if (!info.Exists) { missing++; continue; }
            if (info.Length != entry.Length || Math.Abs((info.LastWriteTimeUtc - entry.WriteUtc).TotalSeconds) > 2)
            {
                changed++;
                continue;
            }
            try
            {
                delete(entry.Path);
                removed++;
                paths.Add(entry.Path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                changed++;
            }
        }
        return new UndoResult(removed, changed, missing, paths);
    }

    public static void Save(UndoRecord? record, string file)
    {
        try
        {
            if (record == null) { File.Delete(file); return; }
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(record));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public static UndoRecord? Load(string file)
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<UndoRecord>(File.ReadAllText(file)) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
