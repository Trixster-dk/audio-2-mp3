using System.Runtime.InteropServices;

namespace Audio2MP3.Core;

public sealed record ScannedFile(string FullPath, string? RelativeDir, long SizeBytes);

public sealed class ScanResult
{
    public List<ScannedFile> Files { get; } = new();
    public int Duplicates { get; set; }
    public int Unsupported { get; set; }
    public List<string> EmptyFolders { get; } = new();
}

public static class FileScanner
{
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int StrCmpLogicalW(string x, string y);

    /// <summary>Sorts like Explorer: "2 song" before "10 song".</summary>
    public sealed class NaturalComparer : IComparer<string>
    {
        public int Compare(string? x, string? y) => StrCmpLogicalW(x ?? "", y ?? "");
    }

    /// <summary>
    /// Expands files and folders into a de-duplicated list. Choosing both "2020" and "2020\08"
    /// never gives a file twice. existingKeys holds the full paths already in the list.
    /// </summary>
    public static ScanResult Scan(
        IEnumerable<string> paths,
        bool includeSubfolders,
        IEnumerable<string> existingKeys,
        CancellationToken ct = default)
    {
        var seen = new HashSet<string>(existingKeys, StringComparer.OrdinalIgnoreCase);
        var result = new ScanResult();
        var natural = new NaturalComparer();

        void Add(string fullPath, string? relativeDir)
        {
            if (!seen.Add(fullPath)) { result.Duplicates++; return; }
            long size = 0;
            try { size = new FileInfo(fullPath).Length; } catch { }
            result.Files.Add(new ScannedFile(fullPath, relativeDir, size));
        }

        foreach (var raw in paths)
        {
            ct.ThrowIfCancellationRequested();
            string path;
            try { path = Path.GetFullPath(raw.Trim().Trim('"')); }
            catch (Exception) { continue; }

            if (Directory.Exists(path))
            {
                var root = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var rootName = Path.GetFileName(root);
                if (rootName.Length == 0) rootName = root.Replace(":", "").Replace("\\", ""); // drive root, e.g. "D:\"
                var options = new EnumerationOptions
                {
                    RecurseSubdirectories = includeSubfolders,
                    IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.System,
                    ReturnSpecialDirectories = false,
                };

                var found = new List<string>();
                foreach (var file in Directory.EnumerateFiles(path, "*", options))
                {
                    ct.ThrowIfCancellationRequested();
                    var name = Path.GetFileName(file);
                    if (name.StartsWith("._", StringComparison.Ordinal)) continue; // macOS resource forks
                    if (Formats.IsSupported(name)) found.Add(file);
                }

                if (found.Count == 0) { result.EmptyFolders.Add(path); continue; }
                found.Sort(natural);
                foreach (var file in found)
                {
                    var dir = Path.GetDirectoryName(file) ?? root;
                    var rel = Path.GetRelativePath(root, dir);
                    var relativeDir = rel == "." ? rootName : Path.Combine(rootName, rel);
                    Add(file, relativeDir);
                }
            }
            else if (File.Exists(path))
            {
                if (Formats.IsSupported(path)) Add(path, null);
                else result.Unsupported++;
            }
        }
        return result;
    }
}
