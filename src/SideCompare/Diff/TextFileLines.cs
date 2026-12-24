using System.Text;

namespace SideCompare.Diff;

public static class TextFileLines
{
    public static string[] Split(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return Array.Empty<string>();
        }

        var lines = new List<string>(Math.Max(8, text.Length / 48));
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r')
            {
                lines.Add(text.Substring(start, i - start));
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                start = i + 1;
            }
            else if (c == '\n')
            {
                lines.Add(text.Substring(start, i - start));
                start = i + 1;
            }
        }

        if (start < text.Length)
        {
            lines.Add(text.Substring(start));
        }

        return lines.ToArray();
    }

    public static bool EndsWithNewline(string? text) =>
        !string.IsNullOrEmpty(text) && (text[^1] == '\n' || text[^1] == '\r');

    public static string Join(IReadOnlyList<string> lines, string newlineSequence, bool endsWithNewline)
    {
        if (lines.Count == 0)
        {
            return string.Empty;
        }

        var text = new StringBuilder();
        for (int i = 0; i < lines.Count; i++)
        {
            if (i > 0)
            {
                text.Append(newlineSequence);
            }

            text.Append(lines[i]);
        }

        if (endsWithNewline)
        {
            text.Append(newlineSequence);
        }

        return text.ToString();
    }

    public static string NormalizeNewlines(string? text, string newlineSequence)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var normalized = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                normalized.Append(newlineSequence);
            }
            else if (c == '\n')
            {
                normalized.Append(newlineSequence);
            }
            else
            {
                normalized.Append(c);
            }
        }

        return normalized.ToString();
    }

    public static string NormalizeEditorText(string? text) => NormalizeNewlines(text, "\r\n");

    public static bool NormalizedEquals(string? left, string? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        int leftIndex = 0;
        int rightIndex = 0;
        while (true)
        {
            bool hasLeft = TryReadNormalized(left, ref leftIndex, out char leftChar);
            bool hasRight = TryReadNormalized(right, ref rightIndex, out char rightChar);
            if (!hasLeft || !hasRight)
            {
                return hasLeft == hasRight;
            }

            if (leftChar != rightChar)
            {
                return false;
            }
        }
    }

    private static bool TryReadNormalized(string? text, ref int index, out char value)
    {
        value = '\0';
        if (text == null || index >= text.Length)
        {
            return false;
        }

        char current = text[index++];
        if (current == '\r')
        {
            if (index < text.Length && text[index] == '\n')
            {
                index++;
            }

            value = '\n';
            return true;
        }

        value = current;
        return true;
    }
}
