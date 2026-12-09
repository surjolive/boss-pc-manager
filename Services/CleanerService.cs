using System.Collections.ObjectModel;
using System.IO;

namespace BossPcManager.Services;

public sealed class CleanerCandidate(string category, string path, long size)
{
    public string Category { get; } = category;
    public string Path { get; } = path;
    public long Size { get; } = size;
    public bool IsSelected { get; set; } = true;
}

public sealed class CleanerService
{
    private const int MaximumFilesPerScan = 30000;

    public async Task<ObservableCollection<CleanerCandidate>> ScanAsync(CancellationToken cancellationToken = default)
    {
        return await Task.Run(() =>
        {
            var results = new ObservableCollection<CleanerCandidate>();
            var roots = GetAllowedRoots();
            foreach (var (category, root, pattern) in roots)
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var file in EnumerateSafeFiles(root, pattern, cancellationToken))
                {
                    try
                    {
                        var info = new FileInfo(file);
                        if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                            continue;
                        results.Add(new CleanerCandidate(category, info.FullName, info.Length));
                        if (results.Count >= MaximumFilesPerScan)
                            return results;
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
                    {
                    }
                }
            }
            return results;
        }, cancellationToken);
    }

    public async Task<(int Deleted, long BytesFreed, int Skipped)> DeleteSelectedAsync(
        IEnumerable<CleanerCandidate> candidates,
        CancellationToken cancellationToken = default)
    {
        var selected = candidates.Where(candidate => candidate.IsSelected).ToArray();
        return await Task.Run(() =>
        {
            var deleted = 0;
            var skipped = 0;
            long bytesFreed = 0;
            var roots = GetAllowedRoots().Select(item => Path.GetFullPath(item.Root)).ToArray();
            foreach (var candidate in selected)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var fullPath = Path.GetFullPath(candidate.Path);
                    if (!roots.Any(root => IsUnderRoot(fullPath, root)) || !File.Exists(fullPath))
                    {
                        skipped++;
                        continue;
                    }
                    var info = new FileInfo(fullPath);
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        skipped++;
                        continue;
                    }
                    var length = info.Length;
                    File.Delete(fullPath);
                    if (!File.Exists(fullPath))
                    {
                        deleted++;
                        bytesFreed += length;
                    }
                    else
                    {
                        skipped++;
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    skipped++;
                }
            }
            return (deleted, bytesFreed, skipped);
        }, cancellationToken);
    }

    private static IEnumerable<(string Category, string Root, string Pattern)> GetAllowedRoots()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        yield return ("User temporary files", Path.GetTempPath(), "*");
        yield return ("Windows temporary files", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"), "*");
        yield return ("Crash dumps", Path.Combine(local, "CrashDumps"), "*.dmp");
        yield return ("Thumbnail cache", Path.Combine(local, "Microsoft", "Windows", "Explorer"), "thumbcache*.db");
        yield return ("Microsoft Edge cache", Path.Combine(local, "Microsoft", "Edge", "User Data", "Default", "Cache", "Cache_Data"), "*");
        yield return ("Google Chrome cache", Path.Combine(local, "Google", "Chrome", "User Data", "Default", "Cache", "Cache_Data"), "*");
        var profiles = Path.Combine(local, "Mozilla", "Firefox", "Profiles");
        if (Directory.Exists(profiles))
        {
            IEnumerable<string> directories;
            try { directories = Directory.EnumerateDirectories(profiles, "*", SearchOption.TopDirectoryOnly).ToArray(); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { directories = []; }
            foreach (var profile in directories)
                yield return ("Firefox cache", Path.Combine(profile, "cache2", "entries"), "*");
        }
    }

    private static IEnumerable<string> EnumerateSafeFiles(string root, string pattern, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(root))
            yield break;

        var allowedRoot = Path.GetFullPath(root);
        var pending = new Stack<string>();
        pending.Push(allowedRoot);
        var yielded = 0;
        while (pending.Count > 0 && yielded < MaximumFilesPerScan)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = pending.Pop();
            IEnumerable<string> files;
            IEnumerable<string> directories;
            try
            {
                files = Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly).ToArray();
                directories = pattern == "*" ? Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly).ToArray() : [];
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                continue;
            }

            foreach (var file in files)
            {
                if (!IsUnderRoot(Path.GetFullPath(file), allowedRoot))
                    continue;
                yield return file;
                if (++yielded >= MaximumFilesPerScan)
                    yield break;
            }

            foreach (var child in directories)
            {
                try
                {
                    if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0 && IsUnderRoot(Path.GetFullPath(child), allowedRoot))
                        pending.Push(child);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
                {
                }
            }
        }
    }

    private static bool IsUnderRoot(string path, string root)
    {
        var relative = Path.GetRelativePath(root, path);
        return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal);
    }
}