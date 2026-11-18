namespace SideCompare.Diff;

public sealed class CompareOutcome
{
    public required FileContent Left { get; init; }
    public required FileContent Right { get; init; }
    public DiffResult? Diff { get; init; }
    public string? Error { get; init; }
    public string? Note { get; init; }
}

public static class CompareEngine
{
    public static CompareOutcome Run(string leftPath, string rightPath, DiffOptions options, CancellationToken cancellationToken)
    {
        var left = FileLoader.Load(leftPath);
        var right = FileLoader.Load(rightPath);

        if (left.Error != null || right.Error != null)
        {
            string error = string.Join(" / ", new[] { left.Error, right.Error }.Where(e => !string.IsNullOrEmpty(e)));
            return new CompareOutcome { Left = left, Right = right, Error = error };
        }

        cancellationToken.ThrowIfCancellationRequested();
        var diff = LineDiffer.Build(left.Lines, right.Lines, options, cancellationToken);

        string? note = null;
        if (diff.HunkCount == 0)
        {
            if (left.NewlineName != right.NewlineName)
            {
                note = $"文本内容相同，换行符不同（{left.NewlineName} / {right.NewlineName}）";
            }
            else if (left.EncodingName != right.EncodingName)
            {
                note = $"文本内容相同，编码不同（{left.EncodingName} / {right.EncodingName}）";
            }
        }

        return new CompareOutcome { Left = left, Right = right, Diff = diff, Note = note };
    }
}
