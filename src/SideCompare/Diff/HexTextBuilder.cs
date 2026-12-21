using System.Text;

namespace SideCompare.Diff;

public static class HexTextBuilder
{
    public static string GetDisplayText(HexLineView? line)
    {
        return Build(line).Text;
    }

    public static (string Text, IReadOnlyList<TextRun> Runs) Build(HexLineView? line)
    {
        if (line == null)
        {
            return (string.Empty, Array.Empty<TextRun>());
        }

        var builder = new StringBuilder(66);
        var runs = new List<TextRun>();

        void Append(string text, bool changed)
        {
            if (text.Length == 0)
            {
                return;
            }

            builder.Append(text);
            if (runs.Count > 0 && runs[^1].Changed == changed)
            {
                var last = runs[^1];
                runs[^1] = new TextRun(last.Text + text, changed);
            }
            else
            {
                runs.Add(new TextRun(text, changed));
            }
        }

        for (int i = 0; i < BinaryDiffer.BytesPerRow; i++)
        {
            bool present = line.IsPresent(i);
            string hex = present ? line.GetByte(i).ToString("X2") : "  ";
            Append(hex, present && line.IsChanged(i));
            if (i < BinaryDiffer.BytesPerRow - 1)
            {
                Append(" ", false);
                if (i == 7)
                {
                    Append(" ", false);
                }
            }
        }

        Append("  ", false);
        for (int i = 0; i < BinaryDiffer.BytesPerRow; i++)
        {
            bool present = line.IsPresent(i);
            byte value = present ? line.GetByte(i) : (byte)0;
            char glyph = present && value >= 0x20 && value <= 0x7E
                ? (char)value
                : present ? '.' : ' ';
            Append(glyph.ToString(), present && line.IsChanged(i));
        }

        return (builder.ToString(), runs);
    }
}
