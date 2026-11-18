using System.IO;
using System.Text;

namespace SideCompare.Diff;

public static class FileSaver
{
    public static void Save(FileContent target, IReadOnlyList<string> lines)
    {
        var text = new StringBuilder();
        for (int i = 0; i < lines.Count; i++)
        {
            if (i > 0)
            {
                text.Append(target.NewlineSequence);
            }

            text.Append(lines[i]);
        }

        if (target.EndsWithNewline && lines.Count > 0)
        {
            text.Append(target.NewlineSequence);
        }

        byte[] body = target.Encoding.GetBytes(text.ToString());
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
