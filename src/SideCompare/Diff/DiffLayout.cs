namespace SideCompare.Diff;

public readonly record struct DiffLineDecoration(RowKind Kind, IReadOnlyList<TextSpan>? ChangedSpans);

public readonly record struct DiffHunkLineRange(int Start, int End, bool HasLine);

public sealed class DiffSideLayout
{
    public DiffSideLayout(
        DiffLineDecoration?[] decorations,
        DiffHunkLineRange[] hunkRanges,
        int[] hunkForLine,
        int lineCount)
    {
        Decorations = decorations;
        HunkRanges = hunkRanges;
        HunkForLine = hunkForLine;
        LineCount = lineCount;
    }

    public DiffLineDecoration?[] Decorations { get; }
    public DiffHunkLineRange[] HunkRanges { get; }
    public int[] HunkForLine { get; }
    public int LineCount { get; }
}

public static class DiffLayoutBuilder
{
    public static DiffSideLayout Build(DiffResult diff, bool left, int lineCount)
    {
        lineCount = Math.Max(0, lineCount);
        var decorations = new DiffLineDecoration?[lineCount];
        int hunkCount = diff.HunkStarts.Count;
        var starts = new int[hunkCount];
        var ends = new int[hunkCount];
        var hasLine = new bool[hunkCount];
        Array.Fill(starts, int.MaxValue);
        Array.Fill(ends, -1);

        for (int rowIndex = 0; rowIndex < diff.Rows.Count; rowIndex++)
        {
            DiffRow row = diff.Rows[rowIndex];
            LineView? view = left ? row.Left : row.Right;
            if (view == null)
            {
                continue;
            }

            int line = view.Number - 1;
            if (line < 0 || line >= lineCount)
            {
                continue;
            }

            decorations[line] = new DiffLineDecoration(row.Kind, BuildChangedSpans(view.Runs));
            if (row.HunkIndex >= 0 && row.HunkIndex < hunkCount)
            {
                hasLine[row.HunkIndex] = true;
                starts[row.HunkIndex] = Math.Min(starts[row.HunkIndex], line);
                ends[row.HunkIndex] = Math.Max(ends[row.HunkIndex], line + 1);
            }
        }

        for (int hunk = 0; hunk < hunkCount; hunk++)
        {
            if (hasLine[hunk])
            {
                continue;
            }

            int hunkStart = diff.HunkStarts[hunk];
            int boundary = -1;
            for (int rowIndex = hunkStart; rowIndex < diff.Rows.Count; rowIndex++)
            {
                if (diff.Rows[rowIndex].HunkIndex != hunk)
                {
                    LineView? next = left ? diff.Rows[rowIndex].Left : diff.Rows[rowIndex].Right;
                    if (next != null)
                    {
                        boundary = next.Number - 1;
                    }

                    break;
                }
            }

            if (boundary < 0)
            {
                for (int rowIndex = hunkStart - 1; rowIndex >= 0; rowIndex--)
                {
                    LineView? previous = left ? diff.Rows[rowIndex].Left : diff.Rows[rowIndex].Right;
                    if (previous != null)
                    {
                        boundary = previous.Number;
                        break;
                    }
                }
            }

            boundary = Math.Clamp(boundary < 0 ? 0 : boundary, 0, lineCount);
            starts[hunk] = boundary;
            ends[hunk] = boundary;
        }

        var ranges = new DiffHunkLineRange[hunkCount];
        var hunkForLine = new int[lineCount];
        Array.Fill(hunkForLine, -1);
        for (int hunk = 0; hunk < hunkCount; hunk++)
        {
            ranges[hunk] = new DiffHunkLineRange(starts[hunk], ends[hunk], hasLine[hunk]);
            if (!hasLine[hunk])
            {
                continue;
            }

            for (int line = starts[hunk]; line < ends[hunk] && line < lineCount; line++)
            {
                hunkForLine[line] = hunk;
            }
        }

        return new DiffSideLayout(decorations, ranges, hunkForLine, lineCount);
    }

    private static IReadOnlyList<TextSpan>? BuildChangedSpans(IReadOnlyList<TextRun>? runs)
    {
        if (runs == null)
        {
            return null;
        }

        List<TextSpan>? spans = null;
        int cursor = 0;
        foreach (TextRun run in runs)
        {
            if (run.Changed && run.Text.Length > 0)
            {
                spans ??= new List<TextSpan>();
                spans.Add(new TextSpan(cursor, run.Text.Length));
            }

            cursor += run.Text.Length;
        }

        return spans;
    }
}
