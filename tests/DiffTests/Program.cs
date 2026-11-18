using System.Diagnostics;
using System.Text;
using SideCompare.Diff;
using SideCompare.Directories;

namespace DiffTests;

internal static class Program
{
    private static int _checks;
    private static int _failures;

    private static int Main()
    {
        Run("identical files", IdenticalFiles);
        Run("pure insert", PureInsert);
        Run("pure delete", PureDelete);
        Run("single line replace", SingleLineReplace);
        Run("empty sides", EmptySides);
        Run("insert in middle", InsertInMiddle);
        Run("no trailing newline", NoTrailingNewline);
        Run("ignore case", IgnoreCase);
        Run("ignore whitespace", IgnoreWhitespace);
        Run("word level runs", WordLevelRuns);
        Run("random small files", RandomSmallFiles);
        Run("random repeated lines", RandomRepeatedLines);
        Run("large file speed", LargeFileSpeed);
        Run("encoding detect gbk", EncodingDetectGbk);
        Run("directory basic compare", DirectoryBasic);
        Run("directory content rules", DirectoryContentRules);
        Run("directory type mismatch", DirectoryTypeMismatch);
        Run("directory case insensitive pairing", DirectoryCaseInsensitive);
        Run("directory extension filter", DirectoryExtensionFilter);
        Run("directory exclusions", DirectoryVcsExclusions);
        Run("compare type catalog", CompareTypeCatalogProfiles);

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? $"ALL PASSED ({_checks} checks)"
            : $"FAILED: {_failures} of {_checks} checks");
        return _failures == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        int before = _failures;
        try
        {
            test();
        }
        catch (Exception ex)
        {
            Fail($"{name}: threw {ex}");
        }

        Console.WriteLine(_failures == before ? $"PASS  {name}" : $"FAIL  {name}");
    }

    private static void IdenticalFiles()
    {
        string[] lines = ["alpha", "beta", "gamma"];
        var diff = Build(lines, lines);
        Check(diff.HunkCount == 0, "identical files should have no hunks");
        Check(diff.Rows.Count == 3, "identical files should have 3 rows");
        CheckRowsCover(diff, lines, lines);
    }

    private static void PureInsert()
    {
        string[] left = ["a", "d"];
        string[] right = ["a", "b", "c", "d"];
        var diff = Build(left, right);
        Check(diff.HunkCount == 1, "one insertion block");
        Check(diff.ChangedLineCount == 2, "two inserted lines");
        CheckRowsCover(diff, left, right);
        Check(diff.Rows[1].Kind == RowKind.RightOnly && diff.Rows[1].Right?.Text == "b", "b is right-only");
        Check(diff.Rows[1].Left == null, "filler row has no left line");
    }

    private static void PureDelete()
    {
        string[] left = ["a", "b", "c", "d"];
        string[] right = ["a", "d"];
        var diff = Build(left, right);
        Check(diff.HunkCount == 1, "one deletion block");
        Check(diff.ChangedLineCount == 2, "two deleted lines");
        CheckRowsCover(diff, left, right);
    }

    private static void SingleLineReplace()
    {
        string[] left = ["one", "two", "three"];
        string[] right = ["one", "TWO", "three"];
        var diff = Build(left, right);
        Check(diff.HunkCount == 1, "one change block");
        Check(diff.Rows[1].Kind == RowKind.Changed, "middle row changed");
        Check(diff.Rows[1].Left?.Runs != null, "intra-line runs computed");
        CheckRowsCover(diff, left, right);
    }

    private static void EmptySides()
    {
        var diff = Build([], []);
        Check(diff.Rows.Count == 0 && diff.HunkCount == 0, "empty vs empty");

        var inserted = Build([], ["x", "y"]);
        Check(inserted.Rows.Count == 2 && inserted.HunkCount == 1, "empty vs two lines");
        CheckRowsCover(inserted, [], ["x", "y"]);
    }

    private static void InsertInMiddle()
    {
        string[] left = ["1", "2", "4", "5"];
        string[] right = ["1", "2", "3", "4", "5"];
        var diff = Build(left, right);
        Check(diff.Rows.Count == 5, "aligned rows count");
        Check(diff.Rows[2].Kind == RowKind.RightOnly, "row 2 is inserted");
        Check(diff.Rows[3].Left?.Number == 3 && diff.Rows[3].Right?.Number == 4, "line numbers stay in sync after insert");
        CheckRowsCover(diff, left, right);
    }

    private static void NoTrailingNewline()
    {
        string path = Path.Combine(Path.GetTempPath(), "sidecompare-noeol.txt");
        File.WriteAllText(path, "a\r\nb", new UTF8Encoding(false));
        var loaded = FileLoader.Load(path);
        Check(loaded.Lines.Length == 2, "no phantom line after last newline");
        Check(loaded.NewlineName == "CRLF", "CRLF detected");
        File.Delete(path);
    }

    private static void IgnoreCase()
    {
        var options = new DiffOptions { IgnoreCase = true };
        var diff = LineDiffer.Build(["Hello"], ["HELLO"], options);
        Check(diff.HunkCount == 0, "case-insensitive equal");
    }

    private static void IgnoreWhitespace()
    {
        var options = new DiffOptions { IgnoreWhitespace = true };
        var diff = LineDiffer.Build(["  a b ", "x"], ["ab", "x"], options);
        Check(diff.HunkCount == 0, "whitespace-insensitive equal");
    }

    private static void WordLevelRuns()
    {
        var (leftRuns, rightRuns) = WordDiff.Compute("var value = 1;", "var value = 2;");
        Check(leftRuns != null && rightRuns != null, "word diff produced runs");
        Check(string.Concat(leftRuns!.Select(r => r.Text)) == "var value = 1;", "left runs rebuild text");
        Check(string.Concat(rightRuns!.Select(r => r.Text)) == "var value = 2;", "right runs rebuild text");
        var leftRunList = leftRuns!;
        var rightRunList = rightRuns!;
        Check(leftRunList.Any(r => r.Changed) && rightRunList.Any(r => r.Changed), "some runs marked changed");

        var (cjkLeft, cjkRight) = WordDiff.Compute("这里有一个错误", "这里有两个错误");
        Check(string.Concat(cjkLeft!.Select(r => r.Text)) == "这里有一个错误", "cjk left rebuild");
        Check(string.Concat(cjkRight!.Select(r => r.Text)) == "这里有两个错误", "cjk right rebuild");
        var cjkLeftRuns = cjkLeft!;
        Check(cjkLeftRuns.Count(r => r.Changed) < 3, "cjk diff should not swallow the whole line");
    }

    private static void RandomSmallFiles()
    {
        var random = new Random(12345);
        string[] alphabet = ["a", "b", "c", "d", "e", ""];

        for (int iteration = 0; iteration < 800; iteration++)
        {
            int n = random.Next(0, 26);
            int m = random.Next(0, 26);
            var left = new string[n];
            var right = new string[m];
            for (int i = 0; i < n; i++)
            {
                left[i] = alphabet[random.Next(alphabet.Length)];
            }

            for (int i = 0; i < m; i++)
            {
                right[i] = alphabet[random.Next(alphabet.Length)];
            }

            var diff = Build(left, right);
            CheckRowsCover(diff, left, right);

            int expected = Lcs(left, right);
            int equalRows = diff.Rows.Count(r => r.Kind == RowKind.Equal);
            if (equalRows != expected)
            {
                Fail($"non-minimal diff: matched {equalRows}, optimal {expected} for [{string.Join("|", left)}] vs [{string.Join("|", right)}]");
                return;
            }
        }
    }

    private static void RandomRepeatedLines()
    {
        var random = new Random(777);
        string[] alphabet = ["same", "same", "same", "other", "tail"];

        for (int iteration = 0; iteration < 200; iteration++)
        {
            int n = random.Next(0, 40);
            int m = random.Next(0, 40);
            var left = new string[n];
            var right = new string[m];
            for (int i = 0; i < n; i++)
            {
                left[i] = alphabet[random.Next(alphabet.Length)];
            }

            for (int i = 0; i < m; i++)
            {
                right[i] = alphabet[random.Next(alphabet.Length)];
            }

            var diff = Build(left, right);
            CheckRowsCover(diff, left, right);
            int expected = Lcs(left, right);
            int equalRows = diff.Rows.Count(r => r.Kind == RowKind.Equal);
            if (equalRows != expected)
            {
                Fail($"repeated-line diff not minimal: matched {equalRows}, optimal {expected}");
                return;
            }
        }
    }

    private static void LargeFileSpeed()
    {
        var random = new Random(2024);
        int count = 40000;
        var left = new List<string>(count);
        var right = new List<string>(count);
        for (int i = 0; i < count; i++)
        {
            string line = $"line {i} value={random.Next(1000)}";
            left.Add(line);
            right.Add(line);
        }

        for (int i = 0; i < 400; i++)
        {
            int index = random.Next(right.Count);
            right[index] = $"changed {index} value={random.Next(1000)}";
        }

        var watch = Stopwatch.StartNew();
        var diff = Build(left.ToArray(), right.ToArray());
        watch.Stop();

        Check(diff.HunkCount > 0, "large diff found changes");
        Check(watch.ElapsedMilliseconds < 3000, $"large diff took {watch.ElapsedMilliseconds} ms");
        Console.WriteLine($"      {count:N0} lines, {diff.HunkCount:N0} hunks, {watch.ElapsedMilliseconds} ms");
    }

    private static void EncodingDetectGbk()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        string path = Path.Combine(Path.GetTempPath(), "sidecompare-gbk.txt");
        File.WriteAllBytes(path, Encoding.GetEncoding("GB18030").GetBytes("中文内容\r\n第二行"));
        var loaded = FileLoader.Load(path);
        Check(loaded.EncodingName.Contains("GB"), $"gb18030 detected ({loaded.EncodingName})");
        Check(loaded.Lines.Length == 2 && loaded.Lines[0] == "中文内容", "gb18030 text decoded");
        File.Delete(path);
    }

    private static void DirectoryBasic()
    {
        string left = NewTempDir();
        string right = NewTempDir();
        try
        {
            var stamp = new DateTime(2025, 1, 2, 3, 4, 5);
            WriteFile(left, "same.txt", "same", stamp);
            WriteFile(right, "same.txt", "same", stamp);
            WriteFile(left, "changed.txt", "AAAA", stamp);
            WriteFile(right, "changed.txt", "BBBB", stamp.AddHours(1));
            WriteFile(left, "left.txt", "L", stamp);
            WriteFile(right, "right.txt", "R", stamp);
            WriteFile(left, "sub/f.txt", "f", stamp);
            WriteFile(right, "sub/f.txt", "f", stamp);
            WriteFile(left, "mixed/m.txt", "1", stamp);
            WriteFile(right, "mixed/m.txt", "22", stamp);
            WriteFile(left, "onlyLeftDir/a.txt", "a", stamp);
            WriteFile(right, "onlyRightDir/b.txt", "b", stamp);
            Directory.CreateDirectory(Path.Combine(left, "emptyBoth"));
            Directory.CreateDirectory(Path.Combine(right, "emptyBoth"));

            var result = DirectoryDiff.Compare(left, right);
            var stats = result.Stats;

            Check(stats.SameFiles == 2, $"same files == 2 (got {stats.SameFiles})");
            Check(stats.DifferentFiles == 2, $"different files == 2 (got {stats.DifferentFiles})");
            Check(stats.LeftOnlyFiles == 2, $"left-only files == 2 (got {stats.LeftOnlyFiles})");
            Check(stats.RightOnlyFiles == 2, $"right-only files == 2 (got {stats.RightOnlyFiles})");
            Check(stats.ChangedFiles == 6, $"changed files == 6 (got {stats.ChangedFiles})");

            Check(Find(result.Root, "sub")?.Status == ItemStatus.Same, "all-equal folder marked same");
            Check(Find(result.Root, "mixed")?.Status == ItemStatus.Different, "folder containing a change marked different");
            Check(Find(result.Root, "onlyLeftDir")?.Status == ItemStatus.LeftOnly, "one-sided folder marked left-only");
            Check(Find(result.Root, "onlyLeftDir/a.txt")?.Status == ItemStatus.LeftOnly, "child of one-sided folder scanned");
            Check(Find(result.Root, "emptyBoth")?.Status == ItemStatus.Same, "empty folders on both sides are same");
            Check(Find(result.Root, "sub/f.txt")?.Status == ItemStatus.Same, "nested same file");
            Check(result.Root.Children.Count > 0 && result.Root.Children[0].IsDirectory, "directories sort before files");
        }
        finally
        {
            Cleanup(left, right);
        }
    }

    private static void DirectoryContentRules()
    {
        string left = NewTempDir();
        string right = NewTempDir();
        try
        {
            var stamp = new DateTime(2025, 5, 6, 7, 8, 9);
            WriteFile(left, "time.txt", "SAME", stamp);
            WriteFile(right, "time.txt", "SAME", stamp.AddMinutes(30));
            WriteFile(left, "hidden-change.txt", "AAAA", stamp);
            WriteFile(right, "hidden-change.txt", "BBBB", stamp);
            string padding = new('x', 400_000);
            WriteFile(left, "tail-change.txt", padding + "A", stamp);
            WriteFile(right, "tail-change.txt", padding + "B", stamp);

            var result = DirectoryDiff.Compare(left, right);
            Check(Find(result.Root, "time.txt")?.Status == ItemStatus.Same,
                "same content with different times is same");
            Check(Find(result.Root, "hidden-change.txt")?.Status == ItemStatus.Different,
                "same size and same time still verified byte-for-byte");
            Check(Find(result.Root, "tail-change.txt")?.Status == ItemStatus.Different,
                "difference in the final bytes is detected");
            Check(result.Stats.DifferentFiles == 2, $"exact mode finds both differences (got {result.Stats.DifferentFiles})");
        }
        finally
        {
            Cleanup(left, right);
        }
    }

    private static void DirectoryTypeMismatch()
    {
        string left = NewTempDir();
        string right = NewTempDir();
        try
        {
            var stamp = new DateTime(2025, 2, 2, 2, 2, 2);
            WriteFile(left, "x", "file", stamp);
            WriteFile(right, "x/inside.txt", "inside", stamp);

            var result = DirectoryDiff.Compare(left, right);
            var item = Find(result.Root, "x");
            Check(item != null && item.TypeMismatch, "file vs folder detected as type mismatch");
            Check(item?.Status == ItemStatus.Different, "type mismatch is different");
        }
        finally
        {
            Cleanup(left, right);
        }
    }

    private static void DirectoryCaseInsensitive()
    {
        string left = NewTempDir();
        string right = NewTempDir();
        try
        {
            var stamp = new DateTime(2025, 3, 3, 3, 3, 3);
            WriteFile(left, "Readme.MD", "hello", stamp);
            WriteFile(right, "readme.md", "hello", stamp);
            WriteFile(left, "Sub/One.txt", "one", stamp);
            WriteFile(right, "sub/one.txt", "one", stamp);

            var result = DirectoryDiff.Compare(left, right);
            Check(result.Stats.SameFiles == 2, $"case-different names pair up (same={result.Stats.SameFiles})");
            Check(result.Stats.ChangedFiles == 0, "case-only names are not differences");
            Check(Find(result.Root, "Readme.MD")?.Left?.Name == "Readme.MD", "left casing kept for display");
        }
        finally
        {
            Cleanup(left, right);
        }
    }

    private static void DirectoryExtensionFilter()
    {
        string left = NewTempDir();
        string right = NewTempDir();
        try
        {
            var stamp = new DateTime(2025, 6, 1, 1, 2, 3);
            WriteFile(left, "a.cs", "left", stamp);
            WriteFile(right, "a.cs", "right", stamp);
            WriteFile(left, "b.png", "PNG1", stamp);
            WriteFile(right, "b.png", "PNG2", stamp);
            WriteFile(left, "notes.LUA", "x", stamp);
            WriteFile(right, "notes.LUA", "y", stamp);
            WriteFile(left, "onlyFiltered/.svn-base", "1", stamp);
            WriteFile(right, "onlyFiltered/.svn-base", "2", stamp);
            WriteFile(left, "src/d.cs", "d", stamp);
            WriteFile(right, "src/d.cs", "d", stamp);

            var filter = FileFilter.Parse("*.cs; lua");
            var filtered = DirectoryDiff.Compare(left, right, filter);

            Check(filtered.Stats.LeftFileCount == 3,
                $"only matching extensions are scanned (got {filtered.Stats.LeftFileCount})");
            Check(Find(filtered.Root, "b.png") == null, "non-matching extension is hidden");
            Check(Find(filtered.Root, "onlyFiltered") == null, "folder without matching files is pruned");
            Check(Find(filtered.Root, "notes.LUA")?.Status == ItemStatus.Different,
                "extension matching is case-insensitive");
            Check(Find(filtered.Root, "src/d.cs")?.Status == ItemStatus.Same, "nested matching file kept");
            Check(filtered.Stats.ChangedFiles == 2, $"filtered changes == 2 (got {filtered.Stats.ChangedFiles})");

            var unfiltered = DirectoryDiff.Compare(left, right, FileFilter.Parse("*"));
            Check(unfiltered.Stats.LeftFileCount == 5, $"star filter compares everything (got {unfiltered.Stats.LeftFileCount})");
            Check(Find(unfiltered.Root, "b.png") != null, "star filter keeps other extensions");
            Check(unfiltered.Stats.ChangedFiles == 4, $"unfiltered changes == 4 (got {unfiltered.Stats.ChangedFiles})");

            Check(FileFilter.Parse(null).IncludesAll, "null filter means all files");
            Check(FileFilter.Parse("  ").IncludesAll, "blank filter means all files");
            Check(FileFilter.Parse(".txt").Matches("readme.txt"), "bare dot extension is accepted");
        }
        finally
        {
            Cleanup(left, right);
        }
    }

    private static void DirectoryVcsExclusions()
    {
        string left = NewTempDir();
        string right = NewTempDir();
        try
        {
            var stamp = new DateTime(2025, 7, 7, 7, 7, 7);
            WriteFile(left, ".svn/pristine/a.svn-base", "1", stamp);
            WriteFile(right, ".svn/pristine/a.svn-base", "2", stamp);
            WriteFile(left, ".git/objects/pack/x.pack", "1", stamp);
            WriteFile(right, ".git/objects/pack/x.pack", "2", stamp);
            WriteFile(left, ".hg/store/x.i", "1", stamp);
            WriteFile(right, ".hg/store/x.i", "2", stamp);
            WriteFile(left, "Library/PackageCache/p.cs", "1", stamp);
            WriteFile(right, "Library/PackageCache/p.cs", "2", stamp);
            WriteFile(left, "svn/keep.cs", "1", stamp);
            WriteFile(right, "svn/keep.cs", "2", stamp);
            WriteFile(left, "Libraries/keep.cs", "1", stamp);
            WriteFile(right, "Libraries/keep.cs", "2", stamp);

            var result = DirectoryDiff.Compare(left, right, FileFilter.Parse("*"));
            Check(Find(result.Root, ".svn") == null, "svn metadata directory is excluded");
            Check(Find(result.Root, ".git") == null, "git metadata directory is excluded");
            Check(Find(result.Root, ".hg") == null, "hg metadata directory is excluded");
            Check(Find(result.Root, "Library") == null, "unity Library directory is excluded");
            Check(result.Stats.LeftFileCount == 2, $"only real files are counted (got {result.Stats.LeftFileCount})");
            Check(Find(result.Root, "svn/keep.cs")?.Status == ItemStatus.Different,
                "folder named svn without dot is kept");
            Check(Find(result.Root, "Libraries/keep.cs")?.Status == ItemStatus.Different,
                "folder name with Library prefix is kept");
        }
        finally
        {
            Cleanup(left, right);
        }
    }

    private static void CompareTypeCatalogProfiles()
    {
        var custom = new List<CompareTypeProfile>
        {
            new() { Name = "  我的类型  ", Patterns = " *.cs;*.txt " },
            new() { Name = "我的类型", Patterns = "*.lua" },
            new() { Name = "  ", Patterns = "*.md" },
            new() { Name = "空规则", Patterns = "  " },
            new() { Name = "全部文件", Patterns = "*.png" }
        };

        var customList = CompareTypeCatalog.CreateCustomList(custom);
        Check(customList.Count == 1, $"invalid and duplicate custom types are ignored (got {customList.Count})");
        Check(customList[0].Name == "我的类型", "custom type name is trimmed");
        Check(customList[0].Patterns == "*.cs;*.txt", "custom type patterns are trimmed");

        var display = CompareTypeCatalog.CreateDisplayList(custom);
        Check(display.Count == 4, $"two built-ins, one custom and the placeholder are listed (got {display.Count})");
        Check(display[0].Name == CompareTypeCatalog.AllName, "all-files type comes first");
        Check(display[1].Name == CompareTypeCatalog.CodeName, "code-and-text type follows");
        Check(display[2].Name == "我的类型", "custom type is shown after built-ins");
        Check(display[^1].IsCustomPlaceholder, "custom placeholder is last");
        Check(CompareTypeCatalog.FindByName(display, "我的类型")?.Patterns == "*.cs;*.txt",
            "custom type can be found by name");
        Check(CompareTypeCatalog.FindByPatterns(display, " *.CS;*.TXT ")?.Name == "我的类型",
            "custom type can be found by patterns ignoring case and spaces");
        Check(CompareTypeCatalog.FindByName(display, "不存在") == null, "unknown type name has no match");

        Check(CompareTypeCatalog.IsReservedName("全部文件"), "built-in names are reserved");
        Check(CompareTypeCatalog.IsReservedName("代码与文本"), "built-in names are reserved");
        Check(CompareTypeCatalog.IsReservedName("自定义"), "custom placeholder name is reserved");
        Check(!CompareTypeCatalog.IsReservedName("我的类型"), "custom name is available");

        var clone = customList[0].Clone();
        Check(clone.Name == customList[0].Name && clone.Patterns == customList[0].Patterns,
            "clone keeps name and patterns");
        Check(!ReferenceEquals(clone, customList[0]), "clone is a separate instance");
    }

    private static DirItem? Find(DirItem root, string relativePath)
    {
        var segments = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        DirItem current = root;
        string accumulated = string.Empty;
        foreach (string segment in segments)
        {
            accumulated = accumulated.Length == 0 ? segment : accumulated + "/" + segment;
            var next = current.Children.FirstOrDefault(
                c => string.Equals(c.RelativePath, accumulated, StringComparison.OrdinalIgnoreCase));
            if (next == null)
            {
                return null;
            }

            current = next;
        }

        return current;
    }

    private static string NewTempDir()
    {
        string path = Path.Combine(Path.GetTempPath(), "sidecompare-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void WriteFile(string root, string relativePath, string content, DateTime modified)
    {
        string full = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        string? directory = Path.GetDirectoryName(full);
        if (directory != null)
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(full, content);
        File.SetLastWriteTime(full, modified);
    }

    private static void Cleanup(params string[] directories)
    {
        foreach (string directory in directories)
        {
            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
            catch (Exception)
            {
                // Test cleanup only.
            }
        }
    }

    private static DiffResult Build(string[] left, string[] right)
    {
        return LineDiffer.Build(left, right, new DiffOptions());
    }

    private static void CheckRowsCover(DiffResult diff, IReadOnlyList<string> left, IReadOnlyList<string> right)
    {
        var leftRows = diff.Rows.Where(r => r.Left != null).Select(r => r.Left!.Text).ToArray();
        var rightRows = diff.Rows.Where(r => r.Right != null).Select(r => r.Right!.Text).ToArray();

        Check(leftRows.SequenceEqual(left), "all left lines present in order");
        Check(rightRows.SequenceEqual(right), "all right lines present in order");

        int leftNumber = 1;
        int rightNumber = 1;
        foreach (var row in diff.Rows)
        {
            if (row.Left != null)
            {
                Check(row.Left.Number == leftNumber, $"left line number {row.Left.Number} == {leftNumber}");
                leftNumber++;
            }

            if (row.Right != null)
            {
                Check(row.Right.Number == rightNumber, $"right line number {row.Right.Number} == {rightNumber}");
                rightNumber++;
            }

            if (row.Kind == RowKind.Equal)
            {
                Check(row.Left != null && row.Right != null, "equal row has both sides");
                Check(row.Left!.Text == row.Right!.Text, "equal row texts match");
            }
            else
            {
                Check(row.Left != null || row.Right != null, "changed row has at least one side");
            }
        }

        Check(leftNumber - 1 == left.Count, "left line count consumed");
        Check(rightNumber - 1 == right.Count, "right line count consumed");
    }

    private static int Lcs(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        int[] previous = new int[b.Count + 1];
        int[] current = new int[b.Count + 1];
        for (int i = 1; i <= a.Count; i++)
        {
            for (int j = 1; j <= b.Count; j++)
            {
                current[j] = a[i - 1] == b[j - 1]
                    ? previous[j - 1] + 1
                    : Math.Max(previous[j], current[j - 1]);
            }

            (previous, current) = (current, previous);
            Array.Clear(current);
        }

        return previous[b.Count];
    }

    private static void Check(bool condition, string message)
    {
        _checks++;
        if (!condition)
        {
            Fail(message);
        }
    }

    private static void Fail(string message)
    {
        _failures++;
        Console.WriteLine("      " + message);
    }
}
