using System.IO;
using System.Text;

namespace SideCompare.Diff;

public sealed class FileContent
{
    public required string Path { get; init; }
    public string Text { get; init; } = string.Empty;
    public string[] Lines { get; init; } = Array.Empty<string>();
    public string EncodingName { get; init; } = "未知";
    public string NewlineName { get; init; } = "无换行";
    public Encoding Encoding { get; init; } = new UTF8Encoding(false);
    public byte[] Preamble { get; init; } = Array.Empty<byte>();
    public string NewlineSequence { get; init; } = "\r\n";
    public bool EndsWithNewline { get; init; }
    public long SizeBytes { get; init; }
    public DateTime LastWriteTimeUtc { get; init; }
    public int MaxLineLength { get; init; }
    public bool IsBinary { get; init; }
    public byte[]? RawBytes { get; init; }
    public string? Error { get; init; }

    public string FileName => System.IO.Path.GetFileName(Path);

    public string SizeText
    {
        get
        {
            string[] units = ["B", "KB", "MB", "GB"];
            double value = SizeBytes;
            int unit = 0;
            while (value >= 1024 && unit < units.Length - 1)
            {
                value /= 1024;
                unit++;
            }

            return unit == 0 ? $"{SizeBytes} B" : $"{value:0.#} {units[unit]}";
        }
    }
}

public static class FileLoader
{
    private const long MaxBytes = 256L * 1024 * 1024;
    private const int BinaryProbeBytes = 8192;

    static FileLoader()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static FileContent Load(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return new FileContent { Path = path, Error = "文件不存在" };
            }

            if (info.Length > MaxBytes)
            {
                return new FileContent
                {
                    Path = path,
                    SizeBytes = info.Length,
                    Error = $"文件过大（{info.Length / 1024 / 1024} MB），上限 256 MB"
                };
            }

            byte[] bytes;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bytes = new byte[stream.Length];
                int read = 0;
                while (read < bytes.Length)
                {
                    int chunk = stream.Read(bytes, read, bytes.Length - read);
                    if (chunk <= 0)
                    {
                        break;
                    }

                    read += chunk;
                }

                if (read != bytes.Length)
                {
                    Array.Resize(ref bytes, read);
                }
            }

            var (encoding, bomLength) = DetectEncoding(bytes);
            if (bomLength == 0 && LooksBinary(bytes))
            {
                return new FileContent
                {
                    Path = path,
                    SizeBytes = info.Length,
                    IsBinary = true,
                    RawBytes = bytes,
                    EncodingName = "二进制",
                    LastWriteTimeUtc = info.LastWriteTimeUtc
                };
            }

            string text = encoding.GetString(bytes, bomLength, bytes.Length - bomLength);
            if (text.Length > 0 && text[0] == '\uFEFF')
            {
                text = text[1..];
            }

            var lines = SplitLines(text, out int crlf, out int lf, out int cr, out int maxLineLength);
            string newline = DescribeNewline(crlf, lf, cr);
            string newlineSequence = crlf >= lf && crlf >= cr && crlf > 0
                ? "\r\n"
                : lf >= cr && lf > 0
                    ? "\n"
                    : cr > 0 ? "\r" : Environment.NewLine;
            bool endsWithNewline = text.Length > 0 && (text[^1] == '\n' || text[^1] == '\r');

            return new FileContent
            {
                Path = path,
                Text = text,
                Lines = lines,
                Encoding = encoding,
                Preamble = bytes.AsSpan(0, bomLength).ToArray(),
                NewlineSequence = newlineSequence,
                EndsWithNewline = endsWithNewline,
                LastWriteTimeUtc = info.LastWriteTimeUtc,
                EncodingName = encoding.WebName.ToUpperInvariant() switch
                {
                    "UTF-8" => "UTF-8",
                    "UTF-16" => "UTF-16 LE",
                    "UTF-16BE" => "UTF-16 BE",
                    "UTF-32" => "UTF-32 LE",
                    "GB18030" => "GB18030",
                    "GBK" => "GBK",
                    _ => encoding.WebName
                },
                NewlineName = newline,
                SizeBytes = info.Length,
                MaxLineLength = maxLineLength
            };
        }
        catch (Exception ex)
        {
            return new FileContent { Path = path, Error = $"读取失败：{ex.Message}" };
        }
    }

    public static byte[]? ReadRawBytes(string path, out string? error)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                error = "文件不存在";
                return null;
            }

            if (info.Length > MaxBytes)
            {
                error = $"文件过大（{info.Length / 1024 / 1024} MB），上限 256 MB";
                return null;
            }

            error = null;
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            byte[] bytes = new byte[stream.Length];
            int read = 0;
            while (read < bytes.Length)
            {
                int chunk = stream.Read(bytes, read, bytes.Length - read);
                if (chunk <= 0)
                {
                    break;
                }

                read += chunk;
            }

            if (read != bytes.Length)
            {
                Array.Resize(ref bytes, read);
            }

            return bytes;
        }
        catch (Exception ex)
        {
            error = $"读取失败：{ex.Message}";
            return null;
        }
    }

    private static bool LooksBinary(byte[] bytes)
    {
        int count = Math.Min(bytes.Length, BinaryProbeBytes);
        if (count == 0)
        {
            return false;
        }

        int suspicious = 0;
        for (int i = 0; i < count; i++)
        {
            if (bytes[i] == 0)
            {
                return true;
            }

            if (bytes[i] < 0x09
                || (bytes[i] > 0x0D && bytes[i] < 0x20)
                || bytes[i] == 0x7F)
            {
                suspicious++;
            }
        }

        return suspicious * 20 > count;
    }

    private static (Encoding Encoding, int BomLength) DetectEncoding(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return (new UTF8Encoding(false), 3);
        }

        if (bytes.Length >= 4 && bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0 && bytes[3] == 0)
        {
            return (new UTF32Encoding(false, false), 4);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return (Encoding.Unicode, 2);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return (Encoding.BigEndianUnicode, 2);
        }

        if (IsValidUtf8(bytes))
        {
            return (new UTF8Encoding(false), 0);
        }

        try
        {
            return (Encoding.GetEncoding("GB18030"), 0);
        }
        catch (ArgumentException)
        {
            return (Encoding.Latin1, 0);
        }
    }

    private static bool IsValidUtf8(byte[] bytes)
    {
        try
        {
            new UTF8Encoding(false, true).GetString(bytes);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    private static string[] SplitLines(string text, out int crlf, out int lf, out int cr, out int maxLineLength)
    {
        crlf = 0;
        lf = 0;
        cr = 0;
        int longest = 0;
        var lines = new List<string>(Math.Max(8, text.Length / 48));
        int start = 0;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r')
            {
                AddLine(text, start, i - start);
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    crlf++;
                    i++;
                }
                else
                {
                    cr++;
                }

                start = i + 1;
            }
            else if (c == '\n')
            {
                AddLine(text, start, i - start);
                lf++;
                start = i + 1;
            }
        }

        if (start < text.Length)
        {
            AddLine(text, start, text.Length - start);
        }

        maxLineLength = longest;
        return lines.ToArray();

        void AddLine(string source, int index, int length)
        {
            lines.Add(source.Substring(index, length));
            if (length > longest)
            {
                longest = length;
            }
        }
    }

    private static string DescribeNewline(int crlf, int lf, int cr)
    {
        int kinds = (crlf > 0 ? 1 : 0) + (lf > 0 ? 1 : 0) + (cr > 0 ? 1 : 0);
        if (kinds == 0)
        {
            return "无换行";
        }

        if (kinds > 1)
        {
            return "混合换行";
        }

        return crlf > 0 ? "CRLF" : lf > 0 ? "LF" : "CR";
    }
}
