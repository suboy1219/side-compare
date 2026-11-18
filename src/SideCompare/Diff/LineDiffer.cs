namespace SideCompare.Diff;

public static class LineDiffer
{
    public static DiffResult Build(
        IReadOnlyList<string> left,
        IReadOnlyList<string> right,
        DiffOptions options,
        CancellationToken cancellationToken = default)
    {
        var idMap = new Dictionary<string, int>(Math.Max(16, left.Count + right.Count), StringComparer.Ordinal);
        int[] leftIds = BuildLineIds(left, options, idMap);
        int[] rightIds = BuildLineIds(right, options, idMap);
        var ops = MyersDiff.Diff(leftIds, rightIds, out bool simplified, cancellationToken);

        var rows = new List<DiffRow>(Math.Max(left.Count, right.Count) + 16);
        var hunkStarts = new List<int>();
        int hunkIndex = -1;
        int i = 0;

        while (i < ops.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var op = ops[i];

            if (op.Type == EditType.Equal)
            {
                for (int k = 0; k < op.ACount; k++)
                {
                    int li = op.AStart + k;
                    int ri = op.BStart + k;
                    rows.Add(new DiffRow(
                        rows.Count,
                        RowKind.Equal,
                        new LineView(li + 1, left[li], null),
                        new LineView(ri + 1, right[ri], null),
                        -1));
                }

                i++;
                continue;
            }

            int aStart = int.MaxValue;
            int bStart = int.MaxValue;
            int aCount = 0;
            int bCount = 0;

            while (i < ops.Count && ops[i].Type != EditType.Equal)
            {
                var change = ops[i];
                if (change.ACount > 0)
                {
                    aStart = Math.Min(aStart, change.AStart);
                    aCount += change.ACount;
                }

                if (change.BCount > 0)
                {
                    bStart = Math.Min(bStart, change.BStart);
                    bCount += change.BCount;
                }

                i++;
            }

            hunkIndex++;
            hunkStarts.Add(rows.Count);

            int paired = Math.Min(aCount, bCount);
            for (int k = 0; k < paired; k++)
            {
                int li = aStart + k;
                int ri = bStart + k;
                var (leftRuns, rightRuns) = WordDiff.Compute(left[li], right[ri]);
                rows.Add(new DiffRow(
                    rows.Count,
                    RowKind.Changed,
                    new LineView(li + 1, left[li], leftRuns),
                    new LineView(ri + 1, right[ri], rightRuns),
                    hunkIndex));
            }

            for (int k = paired; k < aCount; k++)
            {
                int li = aStart + k;
                rows.Add(new DiffRow(
                    rows.Count,
                    RowKind.LeftOnly,
                    new LineView(li + 1, left[li], null),
                    null,
                    hunkIndex));
            }

            for (int k = paired; k < bCount; k++)
            {
                int ri = bStart + k;
                rows.Add(new DiffRow(
                    rows.Count,
                    RowKind.RightOnly,
                    null,
                    new LineView(ri + 1, right[ri], null),
                    hunkIndex));
            }
        }

        return new DiffResult(rows, hunkStarts, simplified);
    }

    public static int[] BuildLineIds(IReadOnlyList<string> lines, DiffOptions options, Dictionary<string, int>? sharedMap = null)
    {
        var map = sharedMap ?? new Dictionary<string, int>(Math.Max(16, lines.Count), StringComparer.Ordinal);
        var ids = new int[lines.Count];

        for (int i = 0; i < lines.Count; i++)
        {
            string key = Normalize(lines[i], options);
            if (!map.TryGetValue(key, out int id))
            {
                id = map.Count;
                map.Add(key, id);
            }

            ids[i] = id;
        }

        return ids;
    }

    public static string Normalize(string line, DiffOptions options)
    {
        if (!options.IgnoreWhitespace && !options.IgnoreCase)
        {
            return line;
        }

        if (!options.IgnoreWhitespace)
        {
            return line.ToUpperInvariant();
        }

        var buffer = new System.Text.StringBuilder(line.Length);
        foreach (char c in line)
        {
            if (char.IsWhiteSpace(c))
            {
                continue;
            }

            buffer.Append(options.IgnoreCase ? char.ToUpperInvariant(c) : c);
        }

        return buffer.ToString();
    }
}
