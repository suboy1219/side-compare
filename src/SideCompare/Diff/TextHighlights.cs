using System.Text;

namespace SideCompare.Diff;

public readonly record struct TextSpan(int Start, int Length)
{
    public int End => Start + Length;
}

public enum HighlightKind
{
    None,
    Search,
    CurrentSearch,
    Selection
}

public sealed record StyledTextRun(string Text, bool Changed, HighlightKind Highlight);

internal readonly record struct BaseTextSegment(int Start, int End, bool Changed);

public static class LineHighlightBuilder
{
    public static IReadOnlyList<StyledTextRun> Build(
        string? text,
        IReadOnlyList<TextRun>? baseRuns,
        IReadOnlyList<TextSpan>? searchSpans,
        TextSpan? currentSearchSpan,
        int selectionStart,
        int selectionEnd)
    {
        if (string.IsNullOrEmpty(text))
        {
            return Array.Empty<StyledTextRun>();
        }

        int length = text.Length;
        var segments = BuildBaseSegments(text, baseRuns);
        int selStart = Math.Clamp(selectionStart, 0, length);
        int selEnd = Math.Clamp(selectionEnd, 0, length);
        bool hasSelection = selectionStart >= 0 && selectionEnd > selectionStart && selEnd > selStart;
        TextSpan? current = NormalizeSpan(currentSearchSpan, length);
        var searches = NormalizeSpans(searchSpans, length);

        if (!hasSelection && current == null && searches.Count == 0)
        {
            var plain = new List<StyledTextRun>(segments.Count);
            foreach (var segment in segments)
            {
                AddMerged(plain, text.Substring(segment.Start, segment.End - segment.Start), segment.Changed, HighlightKind.None);
            }

            return plain;
        }

        var boundaries = new List<int>(8 + segments.Count * 2);
        boundaries.Add(0);
        boundaries.Add(length);
        foreach (var segment in segments)
        {
            boundaries.Add(segment.Start);
            boundaries.Add(segment.End);
        }

        if (hasSelection)
        {
            boundaries.Add(selStart);
            boundaries.Add(selEnd);
        }

        foreach (var span in searches)
        {
            boundaries.Add(span.Start);
            boundaries.Add(span.End);
        }

        if (current != null)
        {
            boundaries.Add(current.Value.Start);
            boundaries.Add(current.Value.End);
        }

        boundaries.Sort();
        var result = new List<StyledTextRun>(boundaries.Count);
        int segmentIndex = 0;
        for (int i = 0; i < boundaries.Count - 1; i++)
        {
            int start = boundaries[i];
            int end = boundaries[i + 1];
            if (end <= start)
            {
                continue;
            }

            while (segmentIndex < segments.Count - 1 && start >= segments[segmentIndex].End)
            {
                segmentIndex++;
            }

            bool changed = start >= segments[segmentIndex].Start && start < segments[segmentIndex].End
                && segments[segmentIndex].Changed;

            HighlightKind kind = HighlightKind.None;
            if (current is { } currentSpan && start >= currentSpan.Start && end <= currentSpan.End)
            {
                kind = HighlightKind.CurrentSearch;
            }
            else if (hasSelection && start >= selStart && end <= selEnd)
            {
                kind = HighlightKind.Selection;
            }
            else if (OverlapsAny(searches, start, end))
            {
                kind = HighlightKind.Search;
            }

            AddMerged(result, text.Substring(start, end - start), changed, kind);
        }

        return result;
    }

    private static List<BaseTextSegment> BuildBaseSegments(string text, IReadOnlyList<TextRun>? baseRuns)
    {
        int length = text.Length;
        var segments = new List<BaseTextSegment>();
        int cursor = 0;
        if (baseRuns != null)
        {
            foreach (var run in baseRuns)
            {
                if (string.IsNullOrEmpty(run.Text) || cursor >= length)
                {
                    continue;
                }

                int count = Math.Min(run.Text.Length, length - cursor);
                segments.Add(new BaseTextSegment(cursor, cursor + count, run.Changed));
                cursor += count;
            }
        }

        if (cursor < length)
        {
            segments.Add(new BaseTextSegment(cursor, length, false));
        }

        if (segments.Count == 0)
        {
            segments.Add(new BaseTextSegment(0, length, false));
        }

        return segments;
    }

    private static List<TextSpan> NormalizeSpans(IReadOnlyList<TextSpan>? spans, int length)
    {
        var result = new List<TextSpan>();
        if (spans == null)
        {
            return result;
        }

        foreach (var span in spans)
        {
            TextSpan? normalized = NormalizeSpan(span, length);
            if (normalized != null)
            {
                result.Add(normalized.Value);
            }
        }

        return result;
    }

    private static TextSpan? NormalizeSpan(TextSpan? span, int length)
    {
        if (span == null || span.Value.Length <= 0)
        {
            return null;
        }

        int start = Math.Clamp(span.Value.Start, 0, length);
        int end = Math.Clamp(span.Value.End, 0, length);
        return end > start ? new TextSpan(start, end - start) : null;
    }

    private static bool OverlapsAny(List<TextSpan> spans, int start, int end)
    {
        foreach (var span in spans)
        {
            if (start < span.End && end > span.Start)
            {
                return true;
            }
        }

        return false;
    }

    private static void AddMerged(List<StyledTextRun> runs, string text, bool changed, HighlightKind kind)
    {
        if (text.Length == 0)
        {
            return;
        }

        if (runs.Count > 0)
        {
            var last = runs[^1];
            if (last.Changed == changed && last.Highlight == kind)
            {
                runs[^1] = last with { Text = last.Text + text };
                return;
            }
        }

        runs.Add(new StyledTextRun(text, changed, kind));
    }
}

public static class TextMatchFinder
{
    public static List<TextSpan> FindAll(string? text, string? query)
    {
        var result = new List<TextSpan>();
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(query) || query.Length > text.Length)
        {
            return result;
        }

        int index = 0;
        while (index <= text.Length - query.Length)
        {
            int found = text.IndexOf(query, index, StringComparison.OrdinalIgnoreCase);
            if (found < 0)
            {
                break;
            }

            result.Add(new TextSpan(found, query.Length));
            index = found + query.Length;
        }

        return result;
    }
}

public static class TextSelectionHelper
{
    public static (int Start, int Length) FindWordRange(string? text, int index)
    {
        if (string.IsNullOrEmpty(text))
        {
            return (0, 0);
        }

        index = Math.Clamp(index, 0, text.Length - 1);
        int kind = Classify(text[index]);
        int start = index;
        int end = index + 1;
        while (start > 0 && Classify(text[start - 1]) == kind)
        {
            start--;
        }

        while (end < text.Length && Classify(text[end]) == kind)
        {
            end++;
        }

        return (start, end - start);
    }

    public static string BuildSelectionText(
        int rowCount,
        Func<int, string?> getLine,
        int startRow,
        int startOffset,
        int endRow,
        int endOffset)
    {
        if (rowCount <= 0)
        {
            return string.Empty;
        }

        if (startRow > endRow || (startRow == endRow && startOffset > endOffset))
        {
            (startRow, endRow) = (endRow, startRow);
            (startOffset, endOffset) = (endOffset, startOffset);
        }

        startRow = Math.Clamp(startRow, 0, rowCount - 1);
        endRow = Math.Clamp(endRow, 0, rowCount - 1);

        var builder = new StringBuilder();
        bool hasContent = false;
        for (int row = startRow; row <= endRow; row++)
        {
            string? line = getLine(row);
            if (line == null)
            {
                continue;
            }

            int from = row == startRow ? Math.Clamp(startOffset, 0, line.Length) : 0;
            int to = row == endRow ? Math.Clamp(endOffset, 0, line.Length) : line.Length;
            if (row == endRow && row != startRow && to == 0)
            {
                continue;
            }

            if (to < from)
            {
                continue;
            }

            if (hasContent)
            {
                builder.Append(Environment.NewLine);
            }

            builder.Append(line, from, to - from);
            hasContent = true;
        }

        return builder.ToString();
    }

    private static int Classify(char value)
    {
        if (char.IsWhiteSpace(value))
        {
            return 0;
        }

        return char.IsLetterOrDigit(value) || value == '_' ? 1 : 2;
    }
}
