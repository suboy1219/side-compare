namespace SideCompare.Diff;

public static class BinaryDiffer
{
    public const int BytesPerRow = 16;
    public const long MaxPreviewBytes = 4L * 1024 * 1024;
    private const long PreviewContextBytes = 64L * 1024;

    public static HexDiffResult Build(
        byte[] left,
        byte[] right,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        ScanFull(left, right, out long differentByteCount, out long firstDifference);

        long previewStart = 0;
        if (left.Length > MaxPreviewBytes || right.Length > MaxPreviewBytes)
        {
            long anchor = firstDifference >= 0 ? firstDifference : 0;
            previewStart = Math.Max(0, anchor - PreviewContextBytes);
            previewStart -= previewStart % BytesPerRow;
        }

        long leftPreviewEnd = Math.Min(left.Length, previewStart + MaxPreviewBytes);
        long rightPreviewEnd = Math.Min(right.Length, previewStart + MaxPreviewBytes);
        int leftStart = (int)previewStart;
        int rightStart = (int)previewStart;
        var leftSpan = left.AsSpan(leftStart, (int)(leftPreviewEnd - previewStart));
        var rightSpan = right.AsSpan(rightStart, (int)(rightPreviewEnd - previewStart));

        int leftBlocks = BlockCount(leftSpan.Length);
        int rightBlocks = BlockCount(rightSpan.Length);
        var ids = new Dictionary<BlockKey, int>(Math.Max(16, leftBlocks + rightBlocks));
        int[] leftIds = BuildBlockIds(leftSpan, ids);
        int[] rightIds = BuildBlockIds(rightSpan, ids);
        var operations = MyersDiff.Diff(leftIds, rightIds, out bool simplified, cancellationToken);

        var rows = new List<HexRow>(Math.Max(leftBlocks, rightBlocks) + 8);
        var hunkStarts = new List<int>();
        int hunkIndex = -1;
        int index = 0;

        while (index < operations.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var operation = operations[index];
            if (operation.Type == EditType.Equal)
            {
                for (int offset = 0; offset < operation.ACount; offset++)
                {
                    int leftBlock = operation.AStart + offset;
                    int rightBlock = operation.BStart + offset;
                    rows.Add(new HexRow(
                        rows.Count,
                        RowKind.Equal,
                        CreateLine(leftSpan, previewStart, leftBlock, 0),
                        CreateLine(rightSpan, previewStart, rightBlock, 0),
                        -1));
                }

                index++;
                continue;
            }

            int leftStartBlock = int.MaxValue;
            int rightStartBlock = int.MaxValue;
            int leftCount = 0;
            int rightCount = 0;
            while (index < operations.Count && operations[index].Type != EditType.Equal)
            {
                var change = operations[index];
                if (change.ACount > 0)
                {
                    leftStartBlock = Math.Min(leftStartBlock, change.AStart);
                    leftCount += change.ACount;
                }

                if (change.BCount > 0)
                {
                    rightStartBlock = Math.Min(rightStartBlock, change.BStart);
                    rightCount += change.BCount;
                }

                index++;
            }

            hunkIndex++;
            hunkStarts.Add(rows.Count);

            int paired = Math.Min(leftCount, rightCount);
            for (int offset = 0; offset < paired; offset++)
            {
                int leftBlock = leftStartBlock + offset;
                int rightBlock = rightStartBlock + offset;
                var (leftLine, rightLine) = CreateChangedLines(
                    leftSpan,
                    previewStart,
                    leftBlock,
                    rightSpan,
                    previewStart,
                    rightBlock);
                rows.Add(new HexRow(rows.Count, RowKind.Changed, leftLine, rightLine, hunkIndex));
            }

            for (int offset = paired; offset < leftCount; offset++)
            {
                int leftBlock = leftStartBlock + offset;
                HexLineView line = CreateLine(leftSpan, previewStart, leftBlock, ushort.MaxValue);
                rows.Add(new HexRow(rows.Count, RowKind.LeftOnly, line, null, hunkIndex));
            }

            for (int offset = paired; offset < rightCount; offset++)
            {
                int rightBlock = rightStartBlock + offset;
                HexLineView line = CreateLine(rightSpan, previewStart, rightBlock, ushort.MaxValue);
                rows.Add(new HexRow(rows.Count, RowKind.RightOnly, null, line, hunkIndex));
            }
        }

        return new HexDiffResult(
            rows,
            hunkStarts,
            left.Length,
            right.Length,
            previewStart,
            leftPreviewEnd,
            rightPreviewEnd,
            differentByteCount,
            simplified);
    }

    private static void ScanFull(
        byte[] left,
        byte[] right,
        out long differentByteCount,
        out long firstDifference)
    {
        long different = 0;
        long first = -1;
        int common = Math.Min(left.Length, right.Length);

        for (int i = 0; i < common; i++)
        {
            if (left[i] == right[i])
            {
                continue;
            }

            different++;
            if (first < 0)
            {
                first = i;
            }
        }

        if (left.Length != right.Length)
        {
            different += Math.Abs((long)left.Length - right.Length);
            if (first < 0)
            {
                first = common;
            }
        }

        differentByteCount = different;
        firstDifference = first;
    }

    private static int BlockCount(int length) => (length + BytesPerRow - 1) / BytesPerRow;

    private static int[] BuildBlockIds(ReadOnlySpan<byte> data, Dictionary<BlockKey, int> ids)
    {
        int blocks = BlockCount(data.Length);
        var result = new int[blocks];
        for (int block = 0; block < blocks; block++)
        {
            BlockKey key = ReadBlock(data, block * BytesPerRow);
            if (!ids.TryGetValue(key, out int id))
            {
                id = ids.Count;
                ids.Add(key, id);
            }

            result[block] = id;
        }

        return result;
    }

    private static BlockKey ReadBlock(ReadOnlySpan<byte> data, int offset)
    {
        int length = Math.Min(BytesPerRow, data.Length - offset);
        ulong low = 0;
        ulong high = 0;
        for (int i = 0; i < length; i++)
        {
            if (i < 8)
            {
                low |= (ulong)data[offset + i] << (i * 8);
            }
            else
            {
                high |= (ulong)data[offset + i] << ((i - 8) * 8);
            }
        }

        return new BlockKey(low, high, length);
    }

    private static HexLineView CreateLine(
        ReadOnlySpan<byte> data,
        long baseOffset,
        int blockIndex,
        ushort changedMask)
    {
        int offset = blockIndex * BytesPerRow;
        int length = Math.Min(BytesPerRow, data.Length - offset);
        ulong low = 0;
        ulong high = 0;
        for (int i = 0; i < length; i++)
        {
            if (i < 8)
            {
                low |= (ulong)data[offset + i] << (i * 8);
            }
            else
            {
                high |= (ulong)data[offset + i] << ((i - 8) * 8);
            }
        }

        ushort presentMask = length == 0
            ? (ushort)0
            : (ushort)((1u << length) - 1);
        return new HexLineView(
            baseOffset + offset,
            low,
            high,
            presentMask,
            (ushort)(changedMask & presentMask));
    }

    private static (HexLineView Left, HexLineView Right) CreateChangedLines(
        ReadOnlySpan<byte> left,
        long leftBaseOffset,
        int leftBlock,
        ReadOnlySpan<byte> right,
        long rightBaseOffset,
        int rightBlock)
    {
        int leftOffset = leftBlock * BytesPerRow;
        int rightOffset = rightBlock * BytesPerRow;
        int leftLength = Math.Min(BytesPerRow, left.Length - leftOffset);
        int rightLength = Math.Min(BytesPerRow, right.Length - rightOffset);
        ushort leftChanged = 0;
        ushort rightChanged = 0;

        for (int i = 0; i < BytesPerRow; i++)
        {
            bool leftPresent = i < leftLength;
            bool rightPresent = i < rightLength;
            if (leftPresent && (!rightPresent || left[leftOffset + i] != right[rightOffset + i]))
            {
                leftChanged |= (ushort)(1 << i);
            }

            if (rightPresent && (!leftPresent || left[leftOffset + i] != right[rightOffset + i]))
            {
                rightChanged |= (ushort)(1 << i);
            }
        }

        return (
            CreateLine(left, leftBaseOffset, leftBlock, leftChanged),
            CreateLine(right, rightBaseOffset, rightBlock, rightChanged));
    }

    private readonly record struct BlockKey(ulong Low, ulong High, int Length);
}
