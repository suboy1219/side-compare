namespace SideCompare.Diff;

public enum RowKind
{
    Equal,
    Changed,
    LeftOnly,
    RightOnly
}

public enum EditType
{
    Equal,
    Delete,
    Insert
}

public readonly record struct EditOp(EditType Type, int AStart, int ACount, int BStart, int BCount);

public sealed class TextRun
{
    public TextRun(string text, bool changed)
    {
        Text = text;
        Changed = changed;
    }

    public string Text { get; }
    public bool Changed { get; }
}

public sealed class LineView
{
    public LineView(int number, string text, IReadOnlyList<TextRun>? runs)
    {
        Number = number;
        Text = text;
        Runs = runs;
    }

    public int Number { get; }
    public string Text { get; }

    /// <summary>Null means the whole line is unchanged and can be rendered as plain text.</summary>
    public IReadOnlyList<TextRun>? Runs { get; }
}

public sealed class DiffRow
{
    public DiffRow(int index, RowKind kind, LineView? left, LineView? right, int hunkIndex)
    {
        Index = index;
        Kind = kind;
        Left = left;
        Right = right;
        HunkIndex = hunkIndex;
    }

    public int Index { get; }
    public RowKind Kind { get; }
    public LineView? Left { get; }
    public LineView? Right { get; }

    /// <summary>-1 for equal rows, otherwise the zero-based index of the difference block.</summary>
    public int HunkIndex { get; }
}

public sealed class DiffResult
{
    public DiffResult(IReadOnlyList<DiffRow> rows, IReadOnlyList<int> hunkStarts, bool simplified)
    {
        Rows = rows;
        HunkStarts = hunkStarts;
        Simplified = simplified;
    }

    public IReadOnlyList<DiffRow> Rows { get; }
    public IReadOnlyList<int> HunkStarts { get; }
    public bool Simplified { get; }

    public int HunkCount => HunkStarts.Count;

    public int ChangedLineCount
    {
        get
        {
            int count = 0;
            foreach (var row in Rows)
            {
                if (row.Kind != RowKind.Equal)
                {
                    count++;
                }
            }

            return count;
        }
    }
}

public sealed class DiffOptions
{
    public bool IgnoreWhitespace { get; init; }
    public bool IgnoreCase { get; init; }
}
