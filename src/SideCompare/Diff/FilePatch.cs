namespace SideCompare.Diff;

public sealed record HunkPatch(
    IReadOnlyList<string> SourceLines,
    int SourceFirstLine,
    int SourceLastLine,
    int TargetStart,
    int TargetCount,
    IReadOnlyList<string> NewTargetLines);

public static class FilePatch
{
    public static HunkPatch Build(
        DiffResult diff,
        int hunkIndex,
        bool copyToRight,
        IReadOnlyList<string> targetLines)
    {
        if (hunkIndex < 0 || hunkIndex >= diff.HunkStarts.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(hunkIndex));
        }

        int start = diff.HunkStarts[hunkIndex];
        int end = start + 1;
        while (end < diff.Rows.Count && diff.Rows[end].HunkIndex == hunkIndex)
        {
            end++;
        }

        var sourceLines = new List<string>();
        int sourceFirst = 0;
        int sourceLast = 0;
        int targetFirst = int.MaxValue;
        int targetCount = 0;

        for (int i = start; i < end; i++)
        {
            DiffRow row = diff.Rows[i];
            LineView? source = copyToRight ? row.Left : row.Right;
            if (source != null)
            {
                if (sourceLines.Count == 0)
                {
                    sourceFirst = source.Number;
                }

                sourceLast = source.Number;
                sourceLines.Add(source.Text);
            }

            LineView? target = copyToRight ? row.Right : row.Left;
            if (target != null)
            {
                targetFirst = Math.Min(targetFirst, target.Number);
                targetCount++;
            }
        }

        int targetStart;
        if (targetCount > 0)
        {
            targetStart = targetFirst - 1;
        }
        else
        {
            targetStart = targetLines.Count;
            for (int i = end; i < diff.Rows.Count; i++)
            {
                LineView? next = copyToRight ? diff.Rows[i].Right : diff.Rows[i].Left;
                if (next != null)
                {
                    targetStart = next.Number - 1;
                    break;
                }
            }
        }

        if (targetStart < 0 || targetStart > targetLines.Count || targetStart + targetCount > targetLines.Count)
        {
            throw new InvalidOperationException("目标行范围超出文件内容");
        }

        var newLines = new List<string>(targetLines.Count - targetCount + sourceLines.Count);
        for (int i = 0; i < targetStart; i++)
        {
            newLines.Add(targetLines[i]);
        }

        newLines.AddRange(sourceLines);
        for (int i = targetStart + targetCount; i < targetLines.Count; i++)
        {
            newLines.Add(targetLines[i]);
        }

        return new HunkPatch(sourceLines, sourceFirst, sourceLast, targetStart, targetCount, newLines);
    }
}
