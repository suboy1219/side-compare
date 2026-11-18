namespace SideCompare.Diff;

/// <summary>
/// One side of a hexadecimal row. Bytes are packed into two 64-bit words so a
/// full 16-byte row stays compact even when the preview contains many rows.
/// </summary>
public sealed class HexLineView
{
    private readonly ulong _low;
    private readonly ulong _high;

    public HexLineView(long offset, ulong low, ulong high, ushort presentMask, ushort changedMask)
    {
        Offset = offset;
        _low = low;
        _high = high;
        PresentMask = presentMask;
        ChangedMask = changedMask;
    }

    public long Offset { get; }

    public string OffsetText => Offset.ToString("X8");

    public ushort PresentMask { get; }

    public ushort ChangedMask { get; }

    public bool IsPresent(int index) => (PresentMask & (1 << index)) != 0;

    public bool IsChanged(int index) => (ChangedMask & (1 << index)) != 0;

    public byte GetByte(int index)
    {
        return index < 8
            ? (byte)(_low >> (index * 8))
            : (byte)(_high >> ((index - 8) * 8));
    }
}

public sealed class HexRow
{
    public HexRow(int index, RowKind kind, HexLineView? left, HexLineView? right, int hunkIndex)
    {
        Index = index;
        Kind = kind;
        Left = left;
        Right = right;
        HunkIndex = hunkIndex;
    }

    public int Index { get; }

    public RowKind Kind { get; }

    public HexLineView? Left { get; }

    public HexLineView? Right { get; }

    public int HunkIndex { get; }

    public string LeftOffsetText => Left?.OffsetText ?? string.Empty;

    public string RightOffsetText => Right?.OffsetText ?? string.Empty;
}

public sealed class HexDiffResult
{
    public HexDiffResult(
        IReadOnlyList<HexRow> rows,
        IReadOnlyList<int> hunkStarts,
        long leftLength,
        long rightLength,
        long previewStart,
        long leftPreviewEnd,
        long rightPreviewEnd,
        long differentByteCount,
        bool simplified)
    {
        Rows = rows;
        HunkStarts = hunkStarts;
        LeftLength = leftLength;
        RightLength = rightLength;
        PreviewStart = previewStart;
        LeftPreviewEnd = leftPreviewEnd;
        RightPreviewEnd = rightPreviewEnd;
        DifferentByteCount = differentByteCount;
        Simplified = simplified;
    }

    public IReadOnlyList<HexRow> Rows { get; }

    public IReadOnlyList<int> HunkStarts { get; }

    public long LeftLength { get; }

    public long RightLength { get; }

    public long PreviewStart { get; }

    public long LeftPreviewEnd { get; }

    public long RightPreviewEnd { get; }

    public long DifferentByteCount { get; }

    public bool Simplified { get; }

    public int HunkCount => HunkStarts.Count;

    public bool Truncated =>
        PreviewStart > 0
        || LeftPreviewEnd < LeftLength
        || RightPreviewEnd < RightLength;

    public bool IsTruncatedFor(bool left, long size)
    {
        return PreviewStart > 0 || size > (left ? LeftPreviewEnd : RightPreviewEnd);
    }
}
