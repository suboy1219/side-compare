using System.IO;
using System.Text;

namespace SideCompare.Diff;

public static class FileSaver
{
    public static void Save(FileContent target, IReadOnlyList<string> lines)
    {
        string text = TextFileLines.Join(lines, target.NewlineSequence, target.EndsWithNewline && lines.Count > 0);
        SaveBytes(target, target.Encoding.GetBytes(text));
    }

    public static void SaveText(FileContent target, string text)
    {
        string normalized = TextFileLines.NormalizeNewlines(text, target.NewlineSequence);
        SaveBytes(target, target.Encoding.GetBytes(normalized));
    }

    private static void SaveBytes(FileContent target, byte[] body)
    {
        string temp = target.Path + ".sidecompare-" + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                if (target.Preamble.Length > 0)
                {
                    stream.Write(target.Preamble, 0, target.Preamble.Length);
                }

                stream.Write(body, 0, body.Length);
                stream.Flush(true);
            }

            File.Move(temp, target.Path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try
                {
                    File.Delete(temp);
                }
                catch (IOException)
                {
                    // Leave the temporary file behind if it cannot be removed.
                }
            }
        }
    }
}
