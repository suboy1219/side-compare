namespace SideCompare.Directories;

public sealed class FileFilter
{
    public const string DefaultText =
        "*.cs;*.lua;*.js;*.ts;*.tsx;*.jsx;*.vue;*.json;*.xml;*.txt;*.md;"
        + "*.h;*.hpp;*.c;*.cc;*.cpp;*.hlsl;*.shader;*.cginc;*.uss;*.uxml;*.asmdef;"
        + "*.yaml;*.yml;*.ini;*.cfg;*.conf;*.csv;*.sql;*.py;*.java;*.go;*.rs;*.php;"
        + "*.bat;*.cmd;*.ps1;*.sh;*.html;*.css;*.scss;*.less";

    private static readonly char[] Separators = [';', ',', ' ', '\t', '\r', '\n'];

    private readonly HashSet<string>? _suffixes;

    private FileFilter(HashSet<string>? suffixes)
    {
        _suffixes = suffixes;
    }

    public bool IncludesAll => _suffixes == null;

    public static FileFilter All { get; } = new(null);

    public static FileFilter Parse(string? text)
    {
        var suffixes = ParseSuffixes(text, out bool includesAll);
        if (includesAll || suffixes.Count == 0)
        {
            return All;
        }

        return new FileFilter(new HashSet<string>(suffixes, StringComparer.OrdinalIgnoreCase));
    }

    public static IReadOnlyList<string> ParseSuffixes(string? text, out bool includesAll)
    {
        var suffixes = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(text))
        {
            includesAll = true;
            return suffixes;
        }

        includesAll = false;
        foreach (string raw in text.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            string token = raw.Trim();
            if (token is "*" or "*.*")
            {
                includesAll = true;
                continue;
            }

            string? suffix = NormalizeSuffix(token);
            if (suffix != null && seen.Add(suffix))
            {
                suffixes.Add(suffix);
            }
        }

        return suffixes;
    }

    public static string? NormalizeSuffix(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        token = token.Trim();
        if (token is "*" or "*.*")
        {
            return null;
        }

        if (token.StartsWith("*.", StringComparison.Ordinal))
        {
            token = token[2..];
        }
        else if (token.StartsWith('*'))
        {
            token = token[1..];
        }

        if (token.StartsWith('.'))
        {
            token = token[1..];
        }

        if (token.Length == 0 || token.IndexOfAny(['*', '?', '/', '\\', ' ', '\t', '\r', '\n', ';', ',']) >= 0)
        {
            return null;
        }

        return "." + token;
    }

    public static string FormatSuffixes(IEnumerable<string> suffixes)
    {
        return string.Join(";", suffixes.Select(
            suffix => "*" + (suffix.StartsWith('.') ? suffix : "." + suffix)));
    }

    public bool Matches(string fileName)
    {
        if (_suffixes == null)
        {
            return true;
        }

        foreach (string suffix in _suffixes)
        {
            if (fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
