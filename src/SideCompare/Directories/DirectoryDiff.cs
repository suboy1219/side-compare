using System.Buffers;
using System.Diagnostics;
using System.IO;

namespace SideCompare.Directories;

public enum ItemStatus
{
    Same,
    Different,
    LeftOnly,
    RightOnly
}

public sealed class FileFacts
{
    public required string FullPath { get; init; }
    public required string Name { get; init; }
    public long Size { get; init; }
    public DateTime ModifiedLocal { get; init; }
    public bool IsDirectory { get; init; }
    public bool IsReparsePoint { get; init; }
}

public sealed class DirItem
{
    public required string Name { get; init; }
    public required string RelativePath { get; init; }
    public bool IsDirectory { get; init; }
    public bool TypeMismatch { get; init; }
    public FileFacts? Left { get; init; }
    public FileFacts? Right { get; init; }
    public ItemStatus Status { get; set; }
    public bool ScanFailed { get; set; }
    public List<DirItem> Children { get; } = new();

    public bool HasChildren => Children.Count > 0;
}

public sealed class DirectoryCompareProgress
{
    public required string Stage { get; init; }
    public int Done { get; init; }
    public int Total { get; init; }
}

public sealed class DirectoryStats
{
    public int SameFiles { get; set; }
    public int DifferentFiles { get; set; }
    public int LeftOnlyFiles { get; set; }
    public int RightOnlyFiles { get; set; }
    public int CompareErrors { get; set; }
    public int ScanErrors { get; set; }
    public int LeftFileCount { get; set; }
    public int RightFileCount { get; set; }
    public long LeftBytes { get; set; }
    public long RightBytes { get; set; }
    public long ElapsedMs { get; set; }

    public int ChangedFiles => DifferentFiles + LeftOnlyFiles + RightOnlyFiles;
}

public sealed class DirectoryDiffResult
{
    public required DirItem Root { get; init; }
    public required DirectoryStats Stats { get; init; }
}

public static class DirectoryDiff
{
    public static DirectoryDiffResult Compare(
        string leftRoot,
        string rightRoot,
        FileFilter? filter = null,
        IProgress<DirectoryCompareProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var watch = Stopwatch.StartNew();
        var context = new BuildContext(filter ?? FileFilter.All, progress, cancellationToken);
        var root = new DirItem { Name = string.Empty, RelativePath = string.Empty, IsDirectory = true };

        context.BuildChildren(root, leftRoot.TrimEnd('\\', '/'), rightRoot.TrimEnd('\\', '/'), 0);
        context.ComparePendingFiles();
        Rollup(root);

        var stats = new DirectoryStats();
        Accumulate(root, stats);
        stats.ElapsedMs = watch.ElapsedMilliseconds;
        progress?.Report(new DirectoryCompareProgress { Stage = "完成", Done = 1, Total = 1 });

        return new DirectoryDiffResult { Root = root, Stats = stats };
    }

    private sealed class BuildContext
    {
        private const int MaxDepth = 64;
        private const int BufferSize = 128 * 1024;

        private readonly FileFilter _filter;
        private readonly IProgress<DirectoryCompareProgress>? _progress;
        private readonly CancellationToken _cancellationToken;
        private readonly List<(DirItem Item, string Left, string Right)> _pending = new();
        private readonly object _progressLock = new();

        private int _scannedDirectories;
        private int _compareErrors;

        public BuildContext(
            FileFilter filter,
            IProgress<DirectoryCompareProgress>? progress,
            CancellationToken cancellationToken)
        {
            _filter = filter;
            _progress = progress;
            _cancellationToken = cancellationToken;
        }

        public void BuildChildren(DirItem parent, string? leftDir, string? rightDir, int depth)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var (left, leftFailed) = ListDirectory(leftDir);
            var (right, rightFailed) = ListDirectory(rightDir);
            if (leftFailed || rightFailed)
            {
                parent.ScanFailed = true;
            }

            _scannedDirectories++;
            if ((_scannedDirectories & 31) == 0)
            {
                Report("正在扫描目录…", _scannedDirectories, 0);
            }

            var names = new List<string>(left.Count + right.Count);
            names.AddRange(left.Keys);
            foreach (string name in right.Keys)
            {
                if (!left.ContainsKey(name))
                {
                    names.Add(name);
                }
            }

            names.Sort((x, y) =>
            {
                bool dirX = IsDirectoryName(left, right, x);
                bool dirY = IsDirectoryName(left, right, y);
                if (dirX != dirY)
                {
                    return dirX ? -1 : 1;
                }

                int compare = StringComparer.CurrentCultureIgnoreCase.Compare(x, y);
                return compare != 0 ? compare : StringComparer.Ordinal.Compare(x, y);
            });

            foreach (string name in names)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                left.TryGetValue(name, out var leftFacts);
                right.TryGetValue(name, out var rightFacts);

                bool isDirectory = (leftFacts?.IsDirectory ?? false) || (rightFacts?.IsDirectory ?? false);
                bool typeMismatch = leftFacts != null && rightFacts != null
                    && leftFacts.IsDirectory != rightFacts.IsDirectory;
                string relativePath = parent.RelativePath.Length == 0
                    ? name
                    : parent.RelativePath + "/" + name;

                var item = new DirItem
                {
                    Name = leftFacts?.Name ?? rightFacts?.Name ?? name,
                    RelativePath = relativePath,
                    IsDirectory = isDirectory,
                    TypeMismatch = typeMismatch,
                    Left = leftFacts,
                    Right = rightFacts
                };

                if (!isDirectory)
                {
                    item.Status = CompareFileFacts(item, leftFacts, rightFacts);
                }
                else
                {
                    item.Status = leftFacts == null
                        ? ItemStatus.RightOnly
                        : rightFacts == null
                            ? ItemStatus.LeftOnly
                            : ItemStatus.Same;
                }

                parent.Children.Add(item);
                bool scanned = false;
                if (isDirectory && depth < MaxDepth)
                {
                    string? leftPath = leftFacts is { IsDirectory: true, IsReparsePoint: false }
                        ? leftFacts.FullPath
                        : null;
                    string? rightPath = rightFacts is { IsDirectory: true, IsReparsePoint: false }
                        ? rightFacts.FullPath
                        : null;

                    if (leftPath != null || rightPath != null)
                    {
                        BuildChildren(item, leftPath, rightPath, depth + 1);
                        scanned = true;
                    }
                }

                if (scanned && !_filter.IncludesAll && item.Children.Count == 0 && !item.ScanFailed)
                {
                    parent.Children.Remove(item);
                }
            }
        }

        private ItemStatus CompareFileFacts(DirItem item, FileFacts? left, FileFacts? right)
        {
            if (left == null)
            {
                return ItemStatus.RightOnly;
            }

            if (right == null)
            {
                return ItemStatus.LeftOnly;
            }

            if (left.Size != right.Size)
            {
                return ItemStatus.Different;
            }

            if (left.Size == 0)
            {
                return ItemStatus.Same;
            }

            _pending.Add((item, left.FullPath, right.FullPath));
            return ItemStatus.Same;
        }

        public void ComparePendingFiles()
        {
            int total = _pending.Count;
            if (total == 0)
            {
                return;
            }

            Report("正在比较文件内容…", 0, total);
            int done = 0;
            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 8),
                CancellationToken = _cancellationToken
            };

            Parallel.ForEach(_pending, parallelOptions, pair =>
            {
                bool equal;
                try
                {
                    equal = ContentEquals(pair.Left, pair.Right, _cancellationToken);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    equal = false;
                    Interlocked.Increment(ref _compareErrors);
                }

                pair.Item.Status = equal ? ItemStatus.Same : ItemStatus.Different;
                int current = Interlocked.Increment(ref done);
                if ((current & 7) == 0 || current == total)
                {
                    Report("正在比较文件内容…", current, total);
                }
            });
        }

        private void Report(string stage, int done, int total)
        {
            if (_progress == null)
            {
                return;
            }

            lock (_progressLock)
            {
                _progress.Report(new DirectoryCompareProgress { Stage = stage, Done = done, Total = total });
            }
        }

        private bool IsDirectoryName(
            Dictionary<string, FileFacts> left,
            Dictionary<string, FileFacts> right,
            string name)
        {
            return (left.TryGetValue(name, out var leftFacts) && leftFacts.IsDirectory)
                || (right.TryGetValue(name, out var rightFacts) && rightFacts.IsDirectory);
        }

        private (Dictionary<string, FileFacts> Entries, bool Failed) ListDirectory(string? path)
        {
            var entries = new Dictionary<string, FileFacts>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(path))
            {
                return (entries, false);
            }

            bool failed = false;
            try
            {
                var directory = new DirectoryInfo(path);
                if (!directory.Exists)
                {
                    return (entries, true);
                }

                foreach (var info in directory.EnumerateFileSystemInfos("*", new EnumerationOptions
                {
                    IgnoreInaccessible = true,
                    AttributesToSkip = 0,
                    RecurseSubdirectories = false,
                    ReturnSpecialDirectories = false
                }))
                {
                    _cancellationToken.ThrowIfCancellationRequested();
                    if (DirectoryExclusions.IsExcluded(info.Name))
                    {
                        continue;
                    }

                    bool isDirectory = (info.Attributes & FileAttributes.Directory) != 0;
                    if (!isDirectory && !_filter.Matches(info.Name))
                    {
                        continue;
                    }

                    long size = isDirectory ? 0 : (info as FileInfo)?.Length ?? 0;
                    entries[info.Name] = new FileFacts
                    {
                        FullPath = info.FullName,
                        Name = info.Name,
                        Size = size,
                        ModifiedLocal = info.LastWriteTime,
                        IsDirectory = isDirectory,
                        IsReparsePoint = (info.Attributes & FileAttributes.ReparsePoint) != 0
                    };
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
            {
                failed = true;
                // Keep whatever was enumerated; a locked directory should not abort the whole compare.
            }

            return (entries, failed);
        }

        private static bool ContentEquals(string leftPath, string rightPath, CancellationToken cancellationToken)
        {
            using var left = new FileStream(
                leftPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                BufferSize, FileOptions.SequentialScan);
            using var right = new FileStream(
                rightPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                BufferSize, FileOptions.SequentialScan);

            if (left.Length != right.Length)
            {
                return false;
            }

            byte[] leftBuffer = ArrayPool<byte>.Shared.Rent(BufferSize);
            byte[] rightBuffer = ArrayPool<byte>.Shared.Rent(BufferSize);
            try
            {
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int leftRead = ReadFull(left, leftBuffer);
                    int rightRead = ReadFull(right, rightBuffer);
                    if (leftRead != rightRead)
                    {
                        return false;
                    }

                    if (leftRead == 0)
                    {
                        return true;
                    }

                    if (!leftBuffer.AsSpan(0, leftRead).SequenceEqual(rightBuffer.AsSpan(0, rightRead)))
                    {
                        return false;
                    }
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(leftBuffer);
                ArrayPool<byte>.Shared.Return(rightBuffer);
            }
        }

        private static int ReadFull(Stream stream, byte[] buffer)
        {
            int total = 0;
            while (total < BufferSize)
            {
                int read = stream.Read(buffer, total, BufferSize - total);
                if (read <= 0)
                {
                    break;
                }

                total += read;
            }

            return total;
        }
    }

    private static ItemStatus Rollup(DirItem node)
    {
        if (!node.IsDirectory)
        {
            return node.Status;
        }

        bool anyDifference = node.TypeMismatch || node.ScanFailed;
        foreach (var child in node.Children)
        {
            if (Rollup(child) != ItemStatus.Same)
            {
                anyDifference = true;
            }
        }

        if (node.Left == null)
        {
            node.Status = ItemStatus.RightOnly;
        }
        else if (node.Right == null)
        {
            node.Status = ItemStatus.LeftOnly;
        }
        else
        {
            node.Status = anyDifference ? ItemStatus.Different : ItemStatus.Same;
        }

        return node.Status;
    }

    private static void Accumulate(DirItem node, DirectoryStats stats)
    {
        if (node.ScanFailed)
        {
            stats.ScanErrors++;
        }

        if (!node.IsDirectory)
        {
            switch (node.Status)
            {
                case ItemStatus.Same:
                    stats.SameFiles++;
                    break;
                case ItemStatus.Different:
                    stats.DifferentFiles++;
                    break;
                case ItemStatus.LeftOnly:
                    stats.LeftOnlyFiles++;
                    break;
                case ItemStatus.RightOnly:
                    stats.RightOnlyFiles++;
                    break;
            }
        }

        if (node.Left is { IsDirectory: false })
        {
            stats.LeftFileCount++;
            stats.LeftBytes += node.Left.Size;
        }

        if (node.Right is { IsDirectory: false })
        {
            stats.RightFileCount++;
            stats.RightBytes += node.Right.Size;
        }

        foreach (var child in node.Children)
        {
            Accumulate(child, stats);
        }
    }
}

public static class DirectoryFormat
{
    public static string Size(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        double value = bytes;
        string[] units = ["KB", "MB", "GB", "TB"];
        int unit = -1;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return $"{value:0.#} {units[unit]}";
    }
}
