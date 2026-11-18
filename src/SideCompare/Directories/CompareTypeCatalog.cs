namespace SideCompare.Directories;

public static class CompareTypeCatalog
{
    public const string AllName = "全部文件";
    public const string CodeName = "代码与文本";
    public const string CustomName = "自定义";

    public static CompareTypeProfile All { get; } = new()
    {
        Name = AllName,
        Patterns = "*",
        BuiltIn = true
    };

    public static CompareTypeProfile Code { get; } = new()
    {
        Name = CodeName,
        Patterns = FileFilter.DefaultText,
        BuiltIn = true
    };

    public static IReadOnlyList<CompareTypeProfile> BuiltIns { get; } = [All, Code];

    public static CompareTypeProfile Custom { get; } = new()
    {
        Name = CustomName,
        IsCustomPlaceholder = true
    };

    public static List<CompareTypeProfile> CreateDisplayList(IEnumerable<CompareTypeProfile>? customTypes)
    {
        var list = new List<CompareTypeProfile>(BuiltIns.Count + 1);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var builtIn in BuiltIns)
        {
            list.Add(builtIn);
            names.Add(builtIn.Name);
        }

        foreach (var candidate in CreateCustomList(customTypes))
        {
            if (names.Add(candidate.Name))
            {
                list.Add(candidate);
            }
        }

        list.Add(Custom);
        return list;
    }

    public static List<CompareTypeProfile> CreateCustomList(IEnumerable<CompareTypeProfile>? customTypes)
    {
        var list = new List<CompareTypeProfile>();
        var names = new HashSet<string>(BuiltIns.Select(profile => profile.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in customTypes ?? [])
        {
            string name = (candidate.Name ?? string.Empty).Trim();
            string patterns = (candidate.Patterns ?? string.Empty).Trim();
            if (name.Length == 0 || patterns.Length == 0 || !names.Add(name))
            {
                continue;
            }

            list.Add(new CompareTypeProfile { Name = name, Patterns = patterns });
        }

        return list;
    }

    public static CompareTypeProfile? FindByName(IEnumerable<CompareTypeProfile> profiles, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        string trimmed = name.Trim();
        return profiles.FirstOrDefault(
            profile => !profile.IsCustomPlaceholder
                && string.Equals(profile.Name, trimmed, StringComparison.OrdinalIgnoreCase));
    }

    public static CompareTypeProfile? FindByPatterns(IEnumerable<CompareTypeProfile> profiles, string? patterns)
    {
        if (patterns == null)
        {
            return null;
        }

        string trimmed = patterns.Trim();
        return profiles.FirstOrDefault(
            profile => !profile.IsCustomPlaceholder
                && string.Equals(profile.Patterns.Trim(), trimmed, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsReservedName(string name)
    {
        string trimmed = name.Trim();
        return BuiltIns.Any(profile => string.Equals(profile.Name, trimmed, StringComparison.OrdinalIgnoreCase))
            || string.Equals(CustomName, trimmed, StringComparison.OrdinalIgnoreCase);
    }
}
