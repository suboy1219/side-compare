using System.Diagnostics;
using System.Text;
using SideCompare.Diff;
using SideCompare.Directories;
using SideCompare.Ui;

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
        Run("binary byte diff", BinaryByteDiff);
        Run("binary appended bytes", BinaryAppendedBytes);
        Run("binary file compare", BinaryFileCompare);
        Run("binary preview window", BinaryPreviewWindow);
        Run("binary full preview size", BinaryFullPreviewSize);
        Run("binary control-byte detection", BinaryControlByteDetection);
        Run("copy patch left to right", CopyPatchLeftToRight);
        Run("copy patch right to left", CopyPatchRightToLeft);
        Run("file saver keeps format", FileSaverKeepsFormat);
        Run("text file lines", TextFileLinesRoundTrip);
        Run("file saver saves editor text", FileSaverSavesEditorText);
        Run("diff layout decorations", DiffLayoutDecorations);
        Run("edited text recompare", EditedTextRecompare);
        Run("directory basic compare", DirectoryBasic);
        Run("directory content rules", DirectoryContentRules);
        Run("directory type mismatch", DirectoryTypeMismatch);
        Run("directory case insensitive pairing", DirectoryCaseInsensitive);
        Run("directory extension filter", DirectoryExtensionFilter);
        Run("directory exclusions", DirectoryVcsExclusions);
        Run("directory dot-prefix exclusions", DirectoryDotPrefixExclusions);
        Run("compare speed modes", CompareSpeedModes);
        Run("suffix list parsing", SuffixListParsing);
        Run("compare type groups", CompareTypeGroups);
        Run("directory history", DirectoryHistory);
        Run("hex colors", HexColors);
        Run("text search matches", TextSearchMatches);
        Run("text selection and copy", TextSelectionAndCopy);
        Run("line highlight layers", LineHighlightLayers);
        Run("hex display text", HexDisplayText);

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

    private static void TextSearchMatches()
    {
        var spans = TextMatchFinder.FindAll("Alpha alpha ALPHA", "alpha");
        Check(spans.Count == 3, $"three case-insensitive matches (got {spans.Count})");
        Check(spans[0] == new TextSpan(0, 5), "first match starts at 0");
        Check(spans[1] == new TextSpan(6, 5), "second match starts at 6");
        Check(spans[2] == new TextSpan(12, 5), "third match starts at 12");

        var nonOverlapping = TextMatchFinder.FindAll("aaaa", "aa");
        Check(nonOverlapping.Count == 2, "matches do not overlap");
        Check(nonOverlapping[0] == new TextSpan(0, 2) && nonOverlapping[1] == new TextSpan(2, 2),
            "non-overlapping positions");

        Check(TextMatchFinder.FindAll("abc", "").Count == 0, "empty query has no matches");
        Check(TextMatchFinder.FindAll(null, "a").Count == 0, "null text has no matches");

        var cjk = TextMatchFinder.FindAll("订单服务订单", "订单");
        Check(cjk.Count == 2 && cjk[1] == new TextSpan(4, 2), "CJK search positions");
    }

    private static void TextSelectionAndCopy()
    {
        string?[] lines = ["012345", null, "abcdef", "", "xyz"];
        string? Line(int row) => row >= 0 && row < lines.Length ? lines[row] : null;
        string nl = Environment.NewLine;

        Check(TextSelectionHelper.BuildSelectionText(5, Line, 0, 2, 2, 3) == "2345" + nl + "abc",
            "multi-row selection skips filler rows");
        Check(TextSelectionHelper.BuildSelectionText(5, Line, 0, 0, 0, 6) == "012345",
            "single-line selection");
        Check(TextSelectionHelper.BuildSelectionText(5, Line, 1, 0, 2, 1) == "a",
            "selection starting on a filler row");
        Check(TextSelectionHelper.BuildSelectionText(5, Line, 2, 0, 3, 0) == "abcdef",
            "selection ends at start of next row without trailing newline");
        Check(TextSelectionHelper.BuildSelectionText(5, Line, 3, 0, 4, 3) == nl + "xyz",
            "empty line preserved inside selection");
        Check(TextSelectionHelper.BuildSelectionText(5, Line, 4, 1, 4, 2) == "y",
            "partial last row");
        Check(TextSelectionHelper.BuildSelectionText(5, Line, 2, 6, 2, 6) == "",
            "empty selection copies nothing");
        Check(TextSelectionHelper.BuildSelectionText(5, Line, 2, 3, 2, 1) == "bc",
            "reversed endpoints normalize");

        Check(TextSelectionHelper.FindWordRange("foo_bar baz", 2) == (0, 7), "word range with underscore");
        Check(TextSelectionHelper.FindWordRange("foo bar", 3) == (3, 1), "whitespace range");
        Check(TextSelectionHelper.FindWordRange("a.b", 1) == (1, 1), "punctuation range");
        Check(TextSelectionHelper.FindWordRange("订单服务", 1) == (0, 4), "CJK word range");
    }

    private static void LineHighlightLayers()
    {
        var baseRuns = new[] { new TextRun("abc", false), new TextRun("def", true) };
        var search = new[] { new TextSpan(1, 3) };
        var runs = LineHighlightBuilder.Build("abcdef", baseRuns, search, new TextSpan(2, 2), 4, 6);
        Check(string.Concat(runs.Select(run => run.Text)) == "abcdef", "highlight keeps full text");
        Check(KindAt(runs, 0) == HighlightKind.None, "unhighlighted char");
        Check(KindAt(runs, 1) == HighlightKind.Search, "search highlight");
        Check(KindAt(runs, 2) == HighlightKind.CurrentSearch, "current search overrides search");
        Check(KindAt(runs, 3) == HighlightKind.CurrentSearch, "current search range end");
        Check(KindAt(runs, 4) == HighlightKind.Selection, "selection overrides current search");
        Check(KindAt(runs, 5) == HighlightKind.Selection, "selection range end");
        Check(!ChangedAt(runs, 2) && ChangedAt(runs, 3), "changed flag preserved under highlights");

        var overlap = LineHighlightBuilder.Build("abcdef", null, null, new TextSpan(1, 3), 2, 5);
        Check(KindAt(overlap, 2) == HighlightKind.CurrentSearch,
            "current search wins where it overlaps selection");
        Check(KindAt(overlap, 4) == HighlightKind.Selection,
            "selection remains outside current search");

        var plain = LineHighlightBuilder.Build("hello", null, null, null, -1, -1);
        Check(plain.Count == 1 && plain[0] == new StyledTextRun("hello", false, HighlightKind.None),
            "plain text collapses into one run");
        Check(LineHighlightBuilder.Build("", null, null, null, 0, 0).Count == 0, "empty line has no runs");

        var clamped = LineHighlightBuilder.Build("abc", null, null, null, 1, 99);
        Check(KindAt(clamped, 0) == HighlightKind.None
            && KindAt(clamped, 1) == HighlightKind.Selection
            && KindAt(clamped, 2) == HighlightKind.Selection,
            "selection offsets clamp to line length");
    }

    private static void HexDisplayText()
    {
        byte[] leftBytes = Enumerable.Range(0, 16).Select(value => (byte)value).ToArray();
        byte[] rightBytes = (byte[])leftBytes.Clone();
        rightBytes[2] = 0xFE;
        rightBytes[15] = 0x41;

        var diff = BinaryDiffer.Build(leftBytes, rightBytes);
        var row = diff.Rows.First(candidate => candidate.Kind == RowKind.Changed);
        var left = HexTextBuilder.Build(row.Left);
        Check(left.Text.Length == 66, $"hex line length is 66 (got {left.Text.Length})");
        Check(left.Text[..50] == "00 01 02 03 04 05 06 07  08 09 0A 0B 0C 0D 0E 0F  ",
            "hex columns match display layout");
        Check(left.Text[50..] == "................", "non-printable ASCII placeholders");
        Check(string.Concat(left.Runs.Select(run => run.Text)) == left.Text, "hex runs cover the full line");

        var changed = new List<int>();
        int cursor = 0;
        foreach (var run in left.Runs)
        {
            if (run.Changed)
            {
                for (int i = 0; i < run.Text.Length; i++)
                {
                    changed.Add(cursor + i);
                }
            }

            cursor += run.Text.Length;
        }

        Check(changed.SequenceEqual(new[] { 6, 7, 46, 47, 52, 65 }),
            $"changed hex characters (got {string.Join(",", changed)})");

        var right = HexTextBuilder.Build(row.Right);
        Check(right.Text[..50] == "00 01 FE 03 04 05 06 07  08 09 0A 0B 0C 0D 0E 41  ",
            "right hex columns");
        Check(right.Text[65] == 'A', "printable ASCII preview");
        Check(HexTextBuilder.GetDisplayText(null) == "", "null hex line has no text");
    }

    private static HighlightKind KindAt(IReadOnlyList<StyledTextRun> runs, int index)
    {
        int cursor = 0;
        foreach (var run in runs)
        {
            if (index < cursor + run.Text.Length)
            {
                return run.Highlight;
            }

            cursor += run.Text.Length;
        }

        return HighlightKind.None;
    }

    private static bool ChangedAt(IReadOnlyList<StyledTextRun> runs, int index)
    {
        int cursor = 0;
        foreach (var run in runs)
        {
            if (index < cursor + run.Text.Length)
            {
                return run.Changed;
            }

            cursor += run.Text.Length;
        }

        return false;
    }

    private static void BinaryByteDiff()
    {
        byte[] left = Enumerable.Range(0, 64).Select(value => (byte)value).ToArray();
        byte[] right = (byte[])left.Clone();
        right[17] = 0xFF;

        var result = BinaryDiffer.Build(left, right);
        Check(result.HunkCount == 1, $"one changed block (got {result.HunkCount})");
        Check(result.DifferentByteCount == 1, $"one different byte (got {result.DifferentByteCount})");
        Check(result.Rows.Any(row => row.Kind == RowKind.Changed), "changed row present");

        var row = result.Rows.First(row => row.Kind == RowKind.Changed);
        Check(row.Left != null && row.Right != null, "changed row has both sides");
        Check(row.Left!.IsChanged(1) && row.Right!.IsChanged(1), "changed byte is marked on both sides");
        Check(!row.Left.IsChanged(0), "unchanged byte is not marked");
    }

    private static void BinaryAppendedBytes()
    {
        byte[] left = Enumerable.Range(0, 16).Select(value => (byte)value).ToArray();
        byte[] right = [.. left, 0xAA, 0xBB];

        var result = BinaryDiffer.Build(left, right);
        Check(result.HunkCount == 1, $"append is one hunk (got {result.HunkCount})");
        Check(result.DifferentByteCount == 2, $"two appended bytes (got {result.DifferentByteCount})");
        var row = result.Rows.Last();
        Check(row.Kind == RowKind.RightOnly, "appended bytes are right-only");
        Check(row.Right?.Offset == 16 && row.Right.IsPresent(0) && row.Right.IsPresent(1),
            "appended bytes keep their real offset");
        Check(row.Left == null, "appended row has no left side");
    }

    private static void BinaryFileCompare()
    {
        string directory = NewTempDir();
        string left = Path.Combine(directory, "left.bin");
        string right = Path.Combine(directory, "right.bin");
        try
        {
            File.WriteAllBytes(left, [0x00, 0x01, 0x02, 0x03, 0x00]);
            File.WriteAllBytes(right, [0x00, 0x01, 0xFF, 0x03, 0x00]);

            var loaded = FileLoader.Load(left);
            Check(loaded.IsBinary, "binary file detected");
            Check(loaded.Error == null, "binary file is loadable");
            Check(loaded.RawBytes != null && loaded.RawBytes.Length == 5, "binary bytes retained");

            var outcome = CompareEngine.Run(left, right, new DiffOptions(), default);
            Check(outcome.Error == null, "binary comparison succeeds");
            Check(outcome.Diff == null, "binary comparison does not build a text diff");
            Check(outcome.BinaryDiff != null, "binary diff is returned");
            Check(outcome.BinaryDiff?.DifferentByteCount == 1,
                $"one byte differs (got {outcome.BinaryDiff?.DifferentByteCount})");

            string text = Path.Combine(directory, "right.txt");
            File.WriteAllText(text, "hello", new UTF8Encoding(false));
            var mixed = CompareEngine.Run(left, text, new DiffOptions(), default);
            Check(mixed.Error == null, "binary vs text comparison succeeds");
            Check(mixed.Diff == null, "binary vs text does not build a text diff");
            Check(mixed.BinaryDiff != null, "binary vs text uses the byte view");
            Check(mixed.BinaryDiff?.DifferentByteCount > 0, "binary vs text has byte differences");
        }
        finally
        {
            Cleanup(directory);
        }
    }

    private static void BinaryPreviewWindow()
    {
        int size = (int)BinaryDiffer.MaxPreviewBytes + 1024 * 1024;
        byte[] left = new byte[size];
        byte[] right = (byte[])left.Clone();
        right[^2] = 0x7F;

        var result = BinaryDiffer.Build(left, right);
        Check(result.Truncated, "large binary preview is truncated");
        Check(result.PreviewStart > 0, "preview moves near the first difference");
        Check(result.PreviewStart <= size - 2, "preview starts before the difference");
        Check(result.LeftPreviewEnd >= size - 1, "preview includes the difference");
        Check(result.DifferentByteCount == 1, $"full scan counts the late byte (got {result.DifferentByteCount})");
        Check(result.HunkCount == 1, $"late difference is navigable (got {result.HunkCount})");
    }

    private static void BinaryFullPreviewSize()
    {
        byte[] data = new byte[(int)BinaryDiffer.MaxPreviewBytes];
        new Random(1234).NextBytes(data);
        var watch = Stopwatch.StartNew();
        var result = BinaryDiffer.Build(data, (byte[])data.Clone());
        watch.Stop();

        int expectedRows = (int)(BinaryDiffer.MaxPreviewBytes / BinaryDiffer.BytesPerRow);
        Check(result.Rows.Count == expectedRows,
            $"full preview materializes every row (got {result.Rows.Count})");
        Check(result.HunkCount == 0, "identical large files have no hunks");
        Check(!result.Truncated, "a file exactly at the preview limit is not truncated");
        Check(watch.ElapsedMilliseconds < 2500,
            $"4 MB preview built in {watch.ElapsedMilliseconds} ms");
    }

    private static void BinaryControlByteDetection()
    {
        string path = Path.Combine(Path.GetTempPath(), "sidecompare-controls.bin");
        try
        {
            File.WriteAllBytes(path, Enumerable.Repeat((byte)0x01, 512).ToArray());
            var loaded = FileLoader.Load(path);
            Check(loaded.IsBinary, "control-byte data is treated as binary");
            Check(loaded.Error == null, "control-byte data has no load error");
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void CopyPatchLeftToRight()
    {
        var diff = Build(["one", "two", "three"], ["one", "TWO", "three"]);
        var patch = FilePatch.Build(diff, 0, copyToRight: true, ["one", "TWO", "three"]);
        Check(patch.SourceLines.SequenceEqual(["two"]), "changed line is copied");
        Check(patch.TargetStart == 1 && patch.TargetCount == 1, "target range covers the changed line");
        Check(patch.NewTargetLines.SequenceEqual(["one", "two", "three"]), "target becomes the left text");

        var inserted = Build(["a", "d"], ["a", "b", "c", "d"]);
        var insertToRight = FilePatch.Build(inserted, 0, copyToRight: true, ["a", "b", "c", "d"]);
        Check(insertToRight.SourceLines.Count == 0, "left side has no lines to copy for a pure insert");
        Check(insertToRight.TargetStart == 1 && insertToRight.TargetCount == 2, "insert block is removed from the right");
        Check(insertToRight.NewTargetLines.SequenceEqual(["a", "d"]), "right side now matches the left");

        var deleted = Build(["a", "b", "c", "d"], ["a", "d"]);
        var deleteToRight = FilePatch.Build(deleted, 0, copyToRight: true, ["a", "d"]);
        Check(deleteToRight.SourceLines.SequenceEqual(["b", "c"]), "deleted lines are copied back");
        Check(deleteToRight.TargetStart == 1 && deleteToRight.TargetCount == 0, "copy inserts instead of replacing");
        Check(deleteToRight.NewTargetLines.SequenceEqual(["a", "b", "c", "d"]), "right side receives the missing lines");
    }

    private static void CopyPatchRightToLeft()
    {
        var diff = Build(["a", "d"], ["a", "b", "c", "d"]);
        var patch = FilePatch.Build(diff, 0, copyToRight: false, ["a", "d"]);
        Check(patch.SourceLines.SequenceEqual(["b", "c"]), "right-only lines are copied");
        Check(patch.TargetStart == 1 && patch.TargetCount == 0, "lines are inserted into the left side");
        Check(patch.NewTargetLines.SequenceEqual(["a", "b", "c", "d"]), "left side receives the new lines");

        var deleted = Build(["a", "b", "c", "d"], ["a", "d"]);
        var deleteToLeft = FilePatch.Build(deleted, 0, copyToRight: false, ["a", "b", "c", "d"]);
        Check(deleteToLeft.SourceLines.Count == 0, "right side has no lines for the deletion block");
        Check(deleteToLeft.TargetStart == 1 && deleteToLeft.TargetCount == 2, "left block is removed");
        Check(deleteToLeft.NewTargetLines.SequenceEqual(["a", "d"]), "left side now matches the right");

        var appended = Build(["a", "b"], ["a", "b", "c"]);
        var appendToLeft = FilePatch.Build(appended, 0, copyToRight: false, ["a", "b"]);
        Check(appendToLeft.SourceFirstLine == 3 && appendToLeft.SourceLines.SequenceEqual(["c"]),
            "trailing insertion is copied from the right");
        Check(appendToLeft.TargetStart == 2 && appendToLeft.TargetCount == 0,
            "trailing insertion appends at the end of the left file");
        Check(appendToLeft.NewTargetLines.SequenceEqual(["a", "b", "c"]),
            "trailing line is appended");
    }

    private static void FileSaverKeepsFormat()
    {
        string path = Path.Combine(Path.GetTempPath(), "sidecompare-save-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            File.WriteAllText(path, "a\r\nb\r\n", new UTF8Encoding(true));
            var loaded = FileLoader.Load(path);
            Check(loaded.Preamble.Length == 3, "utf-8 bom detected");
            Check(loaded.EndsWithNewline, "trailing newline detected");

            FileSaver.Save(loaded, ["x", "y"]);
            byte[] bytes = File.ReadAllBytes(path);
            Check(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "bom is written back");

            var reloaded = FileLoader.Load(path);
            Check(reloaded.Lines.SequenceEqual(["x", "y"]), "saved lines are reloaded");
            Check(reloaded.EndsWithNewline, "trailing newline is preserved");
            Check(reloaded.NewlineName == "CRLF", "crlf is preserved");
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void TextFileLinesRoundTrip()
    {
        Check(TextFileLines.Split(null).Length == 0, "null text has no lines");
        Check(TextFileLines.Split(string.Empty).Length == 0, "empty text has no lines");
        Check(TextFileLines.Split("\n").SequenceEqual([""]), "lone newline is one empty line");
        Check(TextFileLines.Split("a\r\nb\rc\n").SequenceEqual(["a", "b", "c"]),
            "mixed newlines split into lines");
        Check(!TextFileLines.EndsWithNewline(string.Empty), "empty text has no trailing newline");
        Check(TextFileLines.EndsWithNewline("a\r"), "trailing CR counts as newline");
        Check(TextFileLines.Join(["a", "b"], "\r\n", endsWithNewline: true) == "a\r\nb\r\n",
            "lines join with trailing CRLF");
        Check(TextFileLines.Join(Array.Empty<string>(), "\n", endsWithNewline: true) == string.Empty,
            "empty line list joins to empty text");
        Check(TextFileLines.NormalizeNewlines("a\r\nb\rc\n", "\n") == "a\nb\nc\n",
            "newlines normalize to LF");
        Check(TextFileLines.NormalizeEditorText("a\nb\r\n") == "a\r\nb\r\n",
            "editor text normalizes to CRLF");
        Check(TextFileLines.NormalizedEquals("a\r\nb\r\n", "a\nb\n"),
            "normalized equality ignores newline style");
        Check(!TextFileLines.NormalizedEquals("a\nb", "a\nb\n"),
            "normalized equality detects trailing newline");
        Check(TextFileLines.NormalizedEquals(null, string.Empty),
            "null and empty text are equal");
    }

    private static void FileSaverSavesEditorText()
    {
        string path = Path.Combine(Path.GetTempPath(), "sidecompare-savetext-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            File.WriteAllText(path, "a\nb\n", new UTF8Encoding(false));
            var loaded = FileLoader.Load(path);
            Check(loaded.NewlineName == "LF", "lf detected before save");
            Check(loaded.Preamble.Length == 0, "utf-8 without bom detected");

            FileSaver.SaveText(loaded, "first\r\nsecond\n");
            byte[] bytes = File.ReadAllBytes(path);
            Check(bytes.Length >= 3 && !(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF),
                "save text does not add a bom");
            Check(bytes.SequenceEqual(Encoding.UTF8.GetBytes("first\nsecond\n")),
                "save text restores the original newline style");

            var reloaded = FileLoader.Load(path);
            Check(reloaded.Lines.SequenceEqual(["first", "second"]), "edited lines are saved");
            Check(reloaded.EndsWithNewline, "trailing newline from editor text is saved");
            Check(reloaded.NewlineName == "LF", "newline style is preserved");
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void DiffLayoutDecorations()
    {
        var insertion = Build(["a", "d"], ["a", "b", "c", "d"]);
        var leftInsertion = DiffLayoutBuilder.Build(insertion, left: true, lineCount: 2);
        var rightInsertion = DiffLayoutBuilder.Build(insertion, left: false, lineCount: 4);
        Check(leftInsertion.Decorations.Length == 2, "left decoration count matches lines");
        Check(leftInsertion.Decorations[0]?.Kind == RowKind.Equal
                && leftInsertion.Decorations[1]?.Kind == RowKind.Equal,
            "left equal lines remain undecorated as changed");
        Check(!leftInsertion.HunkRanges[0].HasLine, "left side has no lines for pure insertion");
        Check(leftInsertion.HunkRanges[0].Start == 1 && leftInsertion.HunkRanges[0].End == 1,
            "empty-side hunk anchors at the insertion boundary");
        Check(rightInsertion.Decorations[1]?.Kind == RowKind.RightOnly
                && rightInsertion.Decorations[2]?.Kind == RowKind.RightOnly,
            "inserted right lines are marked right-only");
        Check(rightInsertion.HunkRanges[0].HasLine
                && rightInsertion.HunkRanges[0].Start == 1
                && rightInsertion.HunkRanges[0].End == 3,
            "right hunk covers inserted lines");
        Check(rightInsertion.HunkForLine[1] == 0 && rightInsertion.HunkForLine[2] == 0
                && rightInsertion.HunkForLine[0] == -1,
            "hunk mapping covers only changed lines");

        var change = Build(["a", "one", "z"], ["a", "two", "z"]);
        var leftChange = DiffLayoutBuilder.Build(change, left: true, lineCount: 3);
        Check(leftChange.Decorations[1]?.Kind == RowKind.Changed, "changed line is decorated");
        Check(leftChange.Decorations[1]?.ChangedSpans is { Count: > 0 },
            "changed line has word-level spans");
        Check(leftChange.HunkRanges[0].Start == 1 && leftChange.HunkRanges[0].End == 2,
            "changed line range is mapped");
        Check(leftChange.HunkForLine[1] == 0 && leftChange.HunkForLine[0] == -1,
            "changed line maps to its hunk");

        var emptyLeft = Build([], ["x"]);
        var emptyLayout = DiffLayoutBuilder.Build(emptyLeft, left: true, lineCount: 0);
        Check(emptyLayout.Decorations.Length == 0, "empty side has no decorations");
        Check(!emptyLayout.HunkRanges[0].HasLine && emptyLayout.HunkRanges[0].Start == 0,
            "empty-side layout still records the hunk");
    }

    private static void EditedTextRecompare()
    {
        string[] left = ["alpha", "beta", "gamma"];
        string[] right = ["alpha", "BETA", "gamma"];
        var before = Build(left, right);
        Check(before.HunkCount == 1, "edited source starts with one hunk");

        string[] edited = ["alpha", "BETA", "gamma"];
        var fixedDiff = Build(edited, right);
        Check(fixedDiff.HunkCount == 0, "matching edit clears the hunk");

        string[] appended = ["alpha", "BETA", "gamma", "delta"];
        var appendedDiff = Build(appended, right);
        var layout = DiffLayoutBuilder.Build(appendedDiff, left: true, lineCount: appended.Length);
        Check(appendedDiff.HunkCount == 1, "new edit produces a fresh hunk");
        Check(layout.Decorations[3]?.Kind == RowKind.LeftOnly, "appended line is left-only");
        Check(layout.HunkRanges[0].Start == 3 && layout.HunkRanges[0].End == 4,
            "appended hunk maps to the new line");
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
            WriteFile(left, "onlyFiltered/asset.bin", "1", stamp);
            WriteFile(right, "onlyFiltered/asset.bin", "2", stamp);
            WriteFile(left, "src/d.cs", "d", stamp);
            WriteFile(right, "src/d.cs", "d", stamp);

            var filter = FileFilter.Parse("*.cs; lua");
            var filtered = DirectoryDiff.Compare(left, right, filter);

            Check(filtered.Stats.LeftFileCount == 3,
                $"only matching extensions are scanned (got {filtered.Stats.LeftFileCount})");
            Check(Find(filtered.Root, "b.png") == null, "non-matching extension is hidden");
            Check(Find(filtered.Root, "onlyFiltered") == null, "folder without matching files is pruned");
            Check(filtered.Filtered.Count == 0,
                "file-type filtering does not create directory rows");
            Check(filtered.Stats.FilteredFileCount == 2,
                $"non-matching files are counted (got {filtered.Stats.FilteredFileCount})");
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
            WriteFile(left, "Temp/UnityShaderCompiler/x.tmp", "1", stamp);
            WriteFile(right, "Temp/UnityShaderCompiler/x.tmp", "2", stamp);
            WriteFile(left, "Assets/keep.cs", "1", stamp);
            WriteFile(right, "Assets/keep.cs", "2", stamp);
            WriteFile(left, "Assets/Game/temp/keep.cs", "1", stamp);
            WriteFile(right, "Assets/Game/temp/keep.cs", "2", stamp);
            WriteFile(left, "svn/keep.cs", "1", stamp);
            WriteFile(right, "svn/keep.cs", "2", stamp);
            WriteFile(left, "Libraries/keep.cs", "1", stamp);
            WriteFile(right, "Libraries/keep.cs", "2", stamp);
            WriteFile(left, "Temporary/keep.cs", "1", stamp);
            WriteFile(right, "Temporary/keep.cs", "2", stamp);

            var result = DirectoryDiff.Compare(left, right, FileFilter.Parse("*"));
            Check(Find(result.Root, ".svn") == null, "svn metadata directory is excluded");
            Check(Find(result.Root, ".git") == null, "git metadata directory is excluded");
            Check(Find(result.Root, ".hg") == null, "hg metadata directory is excluded");
            Check(Find(result.Root, "Library") == null, "unity Library directory is excluded");
            Check(Find(result.Root, "Temp") == null, "unity Temp directory is excluded");
            Check(result.Filtered.Any(item => item.RelativePath == "Temp"
                    && item.Reason == FilteredReason.UnityCache
                    && item.OnLeft
                    && item.OnRight),
                "excluded Temp directory is recorded for the filtered-items view");
            Check(result.Filtered.Any(item => item.RelativePath == ".git"
                    && item.Reason == FilteredReason.VersionControl),
                "excluded version-control directory is recorded");
            Check(Find(result.Root, "Assets/Game/temp/keep.cs")?.Status == ItemStatus.Different,
                "nested temp inside Assets is kept");
            Check(!result.Filtered.Any(item =>
                    item.RelativePath.EndsWith("/temp", StringComparison.OrdinalIgnoreCase)),
                "nested temp is not reported as a filtered directory");
            Check(result.Stats.LeftFileCount == 5, $"only real files are counted (got {result.Stats.LeftFileCount})");
            Check(Find(result.Root, "svn/keep.cs")?.Status == ItemStatus.Different,
                "folder named svn without dot is kept");
            Check(Find(result.Root, "Libraries/keep.cs")?.Status == ItemStatus.Different,
                "folder name with Library prefix is kept");
            Check(Find(result.Root, "Temporary/keep.cs")?.Status == ItemStatus.Different,
                "folder name with Temp prefix is kept");

            var anyDepth = new DirectoryExclusionPolicy(
            [
                new DirectoryExclusionRule { Name = "temp", Scope = ExclusionScope.AnyDepth }
            ]);
            var anyDepthResult = DirectoryDiff.Compare(
                left, right, FileFilter.Parse("*"), exclusions: anyDepth);
            Check(Find(anyDepthResult.Root, "Assets/Game/temp") == null,
                "custom any-depth rule excludes nested temp");

            var noRules = new DirectoryExclusionPolicy(Array.Empty<DirectoryExclusionRule>());
            var noRulesResult = DirectoryDiff.Compare(
                left, right, FileFilter.Parse("*"), exclusions: noRules);
            Check(Find(noRulesResult.Root, "Temp") != null,
                "deleting all rules keeps excluded directories");

            var restored = new DirectoryExclusionPolicy(null, ["Temp"]);
            var restoredResult = DirectoryDiff.Compare(
                left, right, FileFilter.Parse("*"), exclusions: restored);
            Check(Find(restoredResult.Root, "Temp") != null,
                "restored path bypasses the exclusion rule");
        }
        finally
        {
            Cleanup(left, right);
        }
    }

    private static void DirectoryDotPrefixExclusions()
    {
        string left = NewTempDir();
        string right = NewTempDir();
        try
        {
            var stamp = new DateTime(2025, 7, 7, 7, 7, 7);
            WriteFile(left, ".github/workflows/ci.yml", "left", stamp);
            WriteFile(right, ".github/workflows/ci.yml", "right", stamp);
            WriteFile(left, ".idea/workspace.xml", "left", stamp);
            WriteFile(right, ".idea/workspace.xml", "right", stamp);
            WriteFile(left, ".vscode/settings.json", "left", stamp);
            WriteFile(right, ".vscode/settings.json", "right", stamp);
            WriteFile(left, ".gitignore", "bin/", stamp);
            WriteFile(right, ".gitignore", "obj/", stamp);
            WriteFile(left, "src/App.cs", "same", stamp);
            WriteFile(right, "src/App.cs", "same", stamp);
            WriteFile(left, "src/Hidden.cs", "left", stamp);
            WriteFile(right, "src/Hidden.cs", "right", stamp);

            Check(DirectoryExclusions.CreateDefaultRules()
                    .Any(rule => rule.Name == DirectoryExclusions.DotPrefixRule),
                "dot-prefix rule is a default rule");
            Check(DirectoryExclusions.MatchesName(".*", ".github"),
                "dot-prefix rule matches hidden directories");
            Check(DirectoryExclusions.MatchesName(".*", ".gitignore"),
                "dot-prefix rule matches hidden files");
            Check(!DirectoryExclusions.MatchesName(".*", "github"),
                "dot-prefix rule does not match ordinary names");
            Check(DirectoryExclusions.MatchesName("*.tmp", "build.tmp"),
                "wildcard rules match suffixes");

            var result = DirectoryDiff.Compare(left, right, FileFilter.Parse("*"));
            Check(Find(result.Root, ".github") == null, "dot-prefixed directory is excluded");
            Check(Find(result.Root, ".idea") == null, "idea directory is excluded");
            Check(Find(result.Root, ".vscode") == null, "vscode directory is excluded");
            Check(Find(result.Root, ".gitignore") == null, "dot-prefixed file is excluded");
            Check(Find(result.Root, "src/App.cs")?.Status == ItemStatus.Same,
                "ordinary files still compare");
            Check(Find(result.Root, "src/Hidden.cs")?.Status == ItemStatus.Different,
                "ordinary differences are still reported");

            Check(result.Filtered.Any(item => item.RelativePath == ".github"
                    && item.Reason == FilteredReason.DotPrefixed
                    && item.IsDirectory
                    && item.OnLeft
                    && item.OnRight),
                "filtered dot-prefixed directory is recorded with its kind");
            Check(result.Filtered.Any(item => item.RelativePath == ".gitignore"
                    && item.Reason == FilteredReason.DotPrefixed
                    && !item.IsDirectory),
                "filtered dot-prefixed file is recorded with its kind");

            var noRules = DirectoryDiff.Compare(
                left,
                right,
                FileFilter.Parse("*"),
                exclusions: new DirectoryExclusionPolicy(Array.Empty<DirectoryExclusionRule>()));
            Check(Find(noRules.Root, ".github") != null,
                "removing the dot-prefix rule keeps hidden directories");

            var migrated = DirectoryExclusions.EnsureRule(
                [new DirectoryExclusionRule { Name = ".git" }],
                DirectoryExclusions.DotPrefixRule);
            Check(migrated.Any(rule => rule.Name == DirectoryExclusions.DotPrefixRule),
                "old settings receive the dot-prefix rule");
            Check(DirectoryExclusions.EnsureRule(migrated, DirectoryExclusions.DotPrefixRule).Count
                    == migrated.Count,
                "dot-prefix migration is idempotent");
        }
        finally
        {
            Cleanup(left, right);
        }
    }

    private static void CompareSpeedModes()
    {
        Check(ComparePerformance.MaxDegreeOfParallelism(CompareSpeedMode.Auto, 8) == 1,
            "auto speed uses a single worker");
        Check(ComparePerformance.MaxDegreeOfParallelism(CompareSpeedMode.Auto, 1) == 1,
            "auto speed always uses at least one worker");
        Check(ComparePerformance.MaxDegreeOfParallelism(CompareSpeedMode.Auto, 64) == 1,
            "auto speed stays at one worker on large machines");
        Check(ComparePerformance.MaxDegreeOfParallelism(CompareSpeedMode.Full, 8) == 16,
            "full speed uses twice the logical core count");
        Check(ComparePerformance.MaxDegreeOfParallelism(CompareSpeedMode.Full, 1) == 2,
            "full speed uses at least two workers");
        Check(ComparePerformance.MaxDegreeOfParallelism(CompareSpeedMode.Full, 64)
                == ComparePerformance.FullSpeedMaxDegree,
            "full speed caps workers at the configured maximum");
        Check(ComparePerformance.BufferSize(CompareSpeedMode.Full)
                > ComparePerformance.BufferSize(CompareSpeedMode.Auto),
            "full speed uses a larger read buffer");
        Check(ComparePerformance.BufferSize(CompareSpeedMode.Auto)
                == ComparePerformance.AutoBufferSize,
            "auto speed uses the gentle read buffer");
        Check(ComparePerformance.AutoBytesPerSecond == 32L * 1024 * 1024,
            "auto speed limits total read throughput to 32 MB/s");
        var speed = new CompareSpeedControl(CompareSpeedMode.Auto);
        Check(speed.Mode == CompareSpeedMode.Auto, "speed control starts in auto mode");
        speed.Mode = CompareSpeedMode.Full;
        Check(speed.Mode == CompareSpeedMode.Full, "speed control switches to full mode at runtime");
        Check(ComparePerformance.CreateThrottle() != null, "auto throttle can be created");

        var gate = new ConcurrencyGate(1);
        var first = gate.WaitAsync(CancellationToken.None);
        Check(first.IsCompleted, "gate admits the first worker immediately");
        var second = gate.WaitAsync(CancellationToken.None);
        Check(!second.IsCompleted, "gate holds the second worker in auto mode");
        gate.SetLimit(ComparePerformance.FullSpeedMaxDegree);
        Check(second.Wait(1000), "raising the gate limit releases waiting workers");
        gate.Release();
        gate.Release();

        string left = NewTempDir();
        string right = NewTempDir();
        try
        {
            var stamp = new DateTime(2025, 7, 7, 7, 7, 7);
            WriteFile(left, "same.cs", "same", stamp);
            WriteFile(right, "same.cs", "same", stamp);
            var result = DirectoryDiff.Compare(
                left,
                right,
                FileFilter.All,
                speedMode: CompareSpeedMode.Full);
            Check(result.Stats.SameFiles == 1, "full speed comparison still returns correct results");
        }
        finally
        {
            Cleanup(left, right);
        }
    }

    private static void SuffixListParsing()
    {
        var suffixes = FileFilter.ParseSuffixes("*.cs; .lua, tar.gz; *.CS; *.", out bool includesAll);
        Check(!includesAll, "suffix list does not mean all files");
        Check(suffixes.SequenceEqual([".cs", ".lua", ".tar.gz"]),
            $"suffixes are normalized and deduplicated ({string.Join(",", suffixes)})");

        Check(FileFilter.NormalizeSuffix("cs") == ".cs", "bare suffix is accepted");
        Check(FileFilter.NormalizeSuffix(".cs") == ".cs", "dot suffix is accepted");
        Check(FileFilter.NormalizeSuffix("*.cs") == ".cs", "star-dot suffix is accepted");
        Check(FileFilter.NormalizeSuffix("*.tar.gz") == ".tar.gz", "multi-part suffix is accepted");
        Check(FileFilter.NormalizeSuffix("*.?") == null, "wildcard suffix is rejected");
        Check(FileFilter.NormalizeSuffix("*") == null, "all-files token is not a suffix");

        _ = FileFilter.ParseSuffixes("*.cs;*", out bool allWhenStarPresent);
        Check(allWhenStarPresent, "star token means all files");
        var blankSuffixes = FileFilter.ParseSuffixes("   ", out bool allWhenBlank);
        Check(blankSuffixes.Count == 0, "blank rules have no explicit suffixes");
        Check(allWhenBlank, "blank rules include all files");

        Check(FileFilter.FormatSuffixes([".cs", ".tar.gz"]) == "*.cs;*.tar.gz",
            "suffixes are formatted back into filter rules");
        Check(FileFilter.Parse("*.tar.gz").Matches("archive.tar.gz"), "multi-part suffix matches");
        Check(!FileFilter.Parse("*.tar.gz").Matches("archive.gz"), "multi-part suffix does not overmatch");
        Check(FileFilter.Parse("*.gitignore").Matches(".gitignore"), "dotfile suffix matches");
    }

    private static void CompareTypeGroups()
    {
        var custom = new List<CompareTypeGroup>
        {
            new() { Name = "C#", FilterText = "*.cs" },
            new() { Name = "c#", FilterText = "*.lua" },
            new() { Name = "全部文件", FilterText = "*.png" },
            new() { Name = "  ", FilterText = "*.md" },
            new() { Name = " Web ", FilterText = "*.html; *.css" }
        };

        var customList = CompareTypeCatalog.CreateCustomList(custom);
        Check(customList.Count == 2, $"invalid and duplicate groups are ignored (got {customList.Count})");
        Check(customList[0].Name == "C#", "custom group name is kept");
        Check(customList[0].FilterText == "*.cs", "custom group filter is kept");
        Check(customList[1].Name == "Web", "custom group name is trimmed");
        Check(customList[1].FilterText == "*.html;*.css", "custom group filter is normalized");

        var display = CompareTypeCatalog.CreateDisplayList(custom);
        Check(display.Count == 5, $"built-ins, two groups and new-item are listed (got {display.Count})");
        Check(display[0].Name == CompareTypeCatalog.AllName, "all-files group comes first");
        Check(display[1].Name == CompareTypeCatalog.CodeName, "code group follows");
        Check(display[^1].IsCreateNew, "new-type item is last");
        Check(CompareTypeCatalog.FindByName(display, "C#")?.FilterText == "*.cs",
            "group can be found by name");
        Check(CompareTypeCatalog.FindByFilterText(display, " *.HTML; *.CSS ")?.Name == "Web",
            "group can be found by filter rules ignoring case and spaces");

        Check(CompareTypeCatalog.IsReservedName("代码与文本"), "built-in names are reserved");
        Check(CompareTypeCatalog.IsReservedName(CompareTypeCatalog.NewName), "new-item name is reserved");
        Check(!CompareTypeCatalog.IsReservedName("C#"), "custom names are available");
        Check(CompareTypeCatalog.CreateUniqueName(display, "C#") == "C# 2",
            "duplicate group name gets a suffix");
        Check(CompareTypeCatalog.NormalizeFilterText("*.cs;*.cs") == "*.cs",
            "filter rules are normalized");
        Check(CompareTypeCatalog.NormalizeFilterText("*") == "*", "all-files filter is preserved");
    }

    private static void DirectoryHistory()
    {
        var history = PathHistory.Create(
            ["D:\\work\\a\\", "d:\\WORK\\A", "", "E:\\b"],
            "D:\\work\\c\\");
        Check(history.SequenceEqual(["D:\\work\\c", "E:\\b", "d:\\WORK\\A"]),
            $"history is normalized, deduplicated and newest-first ({string.Join(" | ", history)})");

        PathHistory.Add(history, "E:\\b");
        Check(history[0] == "E:\\b", "reused path moves to the front");
        Check(history.Count == 3, "reused path is not duplicated");

        PathHistory.Add(history, "   ");
        Check(history.Count == 3, "blank path is ignored");
        Check(PathHistory.Normalize("C:\\") == "C:\\", "drive root keeps its separator");
        Check(PathHistory.Normalize(null) == null, "null path is ignored");

        for (int i = 0; i < 20; i++)
        {
            PathHistory.Add(history, $"F:\\dir{i}");
        }

        Check(history.Count == PathHistory.Limit, $"history is capped at {PathHistory.Limit}");
        Check(history[0] == "F:\\dir19", "newest path stays at the front");
    }

    private static void HexColors()
    {
        Check(HexColor.TryParse("#FDECEE", out byte red, out byte green, out byte blue),
            "six-digit color parses");
        Check(red == 0xFD && green == 0xEC && blue == 0xEE, "color channels are read correctly");

        Check(HexColor.TryParse("fdecee", out _, out _, out _), "color without hash parses");
        Check(HexColor.TryParse("#fff", out red, out green, out blue), "short color parses");
        Check(red == 0xFF && green == 0xFF && blue == 0xFF, "short color is expanded");
        Check(!HexColor.TryParse("#GGGGGG", out _, out _, out _), "invalid hex is rejected");
        Check(!HexColor.TryParse("", out _, out _, out _), "blank color is rejected");
        Check(HexColor.Format(0x25, 0x63, 0xEB) == "#2563EB", "color formats as uppercase hex");
        Check(HexColor.Normalize(" #fff ", "#000000") == "#FFFFFF", "color is normalized");
        Check(HexColor.Normalize("not-a-color", "#123456") == "#123456", "invalid color falls back");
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
