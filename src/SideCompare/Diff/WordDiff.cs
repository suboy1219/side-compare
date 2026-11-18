namespace SideCompare.Diff;

/// <summary>
/// Character/word level refinement for lines that were paired as "changed".
/// </summary>
public static class WordDiff
{
    private const int MaxTokens = 3000;

    public static (IReadOnlyList<TextRun>? Left, IReadOnlyList<TextRun>? Right) Compute(string left, string right)
    {
        if (left.Length == 0 && right.Length == 0)
        {
            return (null, null);
        }

        var leftTokens = Tokenize(left);
        var rightTokens = Tokenize(right);
        if (leftTokens.Count > MaxTokens || rightTokens.Count > MaxTokens)
        {
            return (null, null);
        }

        var idMap = new Dictionary<string, int>(leftTokens.Count + rightTokens.Count, StringComparer.Ordinal);
        int[] leftIds = BuildIds(leftTokens, idMap);
        int[] rightIds = BuildIds(rightTokens, idMap);
        var ops = MyersDiff.Diff(leftIds, rightIds);

        var leftRuns = new List<TextRun>();
        var rightRuns = new List<TextRun>();
        bool anyChange = false;

        foreach (var op in ops)
        {
            switch (op.Type)
            {
                case EditType.Equal:
                    Append(leftRuns, leftTokens, op.AStart, op.ACount, false);
                    Append(rightRuns, rightTokens, op.BStart, op.BCount, false);
                    break;
                case EditType.Delete:
                    anyChange = true;
                    Append(leftRuns, leftTokens, op.AStart, op.ACount, true);
                    break;
                case EditType.Insert:
                    anyChange = true;
                    Append(rightRuns, rightTokens, op.BStart, op.BCount, true);
                    break;
            }
        }

        if (!anyChange)
        {
            return (null, null);
        }

        return (leftRuns, rightRuns);
    }

    private static void Append(List<TextRun> runs, List<string> tokens, int start, int count, bool changed)
    {
        if (count <= 0)
        {
            return;
        }

        var text = string.Concat(tokens.Skip(start).Take(count));
        if (text.Length == 0)
        {
            return;
        }

        if (runs.Count > 0 && runs[^1].Changed == changed)
        {
            var last = runs[^1];
            runs[^1] = new TextRun(last.Text + text, changed);
            return;
        }

        runs.Add(new TextRun(text, changed));
    }

    private static int[] BuildIds(List<string> tokens, Dictionary<string, int> map)
    {
        var ids = new int[tokens.Count];
        for (int i = 0; i < tokens.Count; i++)
        {
            if (!map.TryGetValue(tokens[i], out int id))
            {
                id = map.Count;
                map.Add(tokens[i], id);
            }

            ids[i] = id;
        }

        return ids;
    }

    private static List<string> Tokenize(string text)
    {
        var tokens = new List<string>(Math.Min(text.Length, 512));
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            int start = i;
            if (char.IsWhiteSpace(c))
            {
                while (i < text.Length && char.IsWhiteSpace(text[i]))
                {
                    i++;
                }
            }
            else if (IsWordChar(c))
            {
                while (i < text.Length && IsWordChar(text[i]))
                {
                    i++;
                }
            }
            else
            {
                i++;
            }

            tokens.Add(text[start..i]);
        }

        return tokens;
    }

    private static bool IsWordChar(char c)
    {
        if (char.IsLetterOrDigit(c) || c == '_')
        {
            // Split CJK text per character, otherwise a whole sentence becomes one token.
            return !IsCjk(c);
        }

        return false;
    }

    private static bool IsCjk(char c)
    {
        return c is >= '\u3040' and <= '\u30FF'
            or >= '\u3400' and <= '\u4DBF'
            or >= '\u4E00' and <= '\u9FFF'
            or >= '\uF900' and <= '\uFAFF'
            or >= '\uAC00' and <= '\uD7AF';
    }
}
