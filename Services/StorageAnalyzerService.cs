using System.IO;
using System.Security.Cryptography;

namespace BossPcManager.Services;

public sealed record StorageResult(string Kind, string Path, long Size);

public sealed class StorageAnalyzerService
{
    private const int MaximumFiles = 100000;

    public async Task<IReadOnlyList<StorageResult>> FindLargeFilesAsync(string root, long minimumBytes, CancellationToken cancellationToken = default) =>
        await Task.Run(() => WalkFiles(root, cancellationToken)
            .Select(path => TryGetFile(path))
            .Where(item => item is not null && item.Value.Length >= minimumBytes)
            .Select(item => new StorageResult("Large file", item!.Value.Path, item.Value.Length))
            .OrderByDescending(item => item.Size)
            .Take(250)
            .ToArray(), cancellationToken);

    public async Task<IReadOnlyList<StorageResult>> FindEmptyFoldersAsync(string root, CancellationToken cancellationToken = default) =>
        await Task.Run(() => WalkDirectories(root, cancellationToken)
            .Select(path => IsEmpty(path) ? path : null)
            .Where(path => path is not null)
            .Select(path => new StorageResult("Empty folder", path!, 0))
            .Take(1000)
            .ToArray(), cancellationToken);

    public async Task<IReadOnlyList<StorageResult>> FindDuplicatesAsync(string root, CancellationToken cancellationToken = default) =>
        await Task.Run(() =>
        {
            var duplicateResults = new List<StorageResult>();
            foreach (var group in WalkFiles(root, cancellationToken).Select(TryGetFile).Where(file => file is not null)
                         .GroupBy(file => file!.Value.Length).Where(group => group.Count() > 1))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in group)
                {
                    try
                    {
                        var file = item!.Value;
                        using var stream = File.OpenRead(file!.Path);
                        var hash = Convert.ToHexString(SHA256.HashData(stream));
                        if (hashes.ContainsKey(hash))
                            duplicateResults.Add(new StorageResult("Duplicate", file.Path, file.Length));
                        else
                            hashes[hash] = file.Path;
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                    }
                }
            }
            return duplicateResults.Take(1000).ToArray();
        }, cancellationToken);

    private static IEnumerable<string> WalkFiles(string root, CancellationToken token)
    {
        var count = 0;
        foreach (var directory in WalkDirectories(root, token))
        {
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly).ToArray(); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { continue; }
            foreach (var file in files)
            {
                token.ThrowIfCancellationRequested();
                if (++count > MaximumFiles)
                    yield break;
                yield return file;
            }
        }
    }

    private static IEnumerable<string> WalkDirectories(string root, CancellationToken token)
    {
        var pending = new Stack<string>();
        pending.Push(Path.GetFullPath(root));
        var count = 0;
        while (pending.Count > 0 && count++ < MaximumFiles)
        {
            token.ThrowIfCancellationRequested();
            var directory = pending.Pop();
            yield return directory;
            IEnumerable<string> children;
            try { children = Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly).ToArray(); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { continue; }
            foreach (var child in children)
            {
                try
                {
                    if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0)
                        pending.Push(child);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
    }

    private static (string Path, long Length)? TryGetFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists && (info.Attributes & FileAttributes.ReparsePoint) == 0 ? (path, info.Length) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsEmpty(string path)
    {
        try { return !Directory.EnumerateFileSystemEntries(path).Any(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return false; }
    }
}