using System.IO;

namespace SideCompare.Directories;

public static class PathHistory
{
    public const int Limit = 12;

    public static List<string> Create(IEnumerable<string>? saved, string? current = null)
    {
        var history = new List<string>();
        foreach (string candidate in saved ?? [])
        {
            Add(history, candidate);
        }

        Add(history, current);
        return history;
    }

    public static void Add(List<string> history, string? path)
    {
        string? normalized = Normalize(path);
        if (normalized == null)
        {
            return;
        }

        int existing = history.FindIndex(
            item => string.Equals(item, normalized, StringComparison.OrdinalIgnoreCase));
        if (existing >= 0)
        {
            history.RemoveAt(existing);
        }

        history.Insert(0, normalized);
        if (history.Count > Limit)
        {
            history.RemoveRange(Limit, history.Count - Limit);
        }
    }

    public static string? Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        string trimmed = Path.TrimEndingDirectorySeparator(path.Trim());
        return trimmed.Length == 0 ? null : trimmed;
    }
}
