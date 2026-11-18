namespace SideCompare.Directories;

public static class CompareTypeCatalog
{
    public const string AllName = "全部文件";
    public const string CodeName = "代码与文本";
    public const string NewName = "＋ 新建类型…";

    public static CompareTypeGroup All { get; } = new()
    {
        Name = AllName,
        FilterText = "*",
        BuiltIn = true
    };

    public static CompareTypeGroup Code { get; } = new()
    {
        Name = CodeName,
        FilterText = FileFilter.DefaultText,
        BuiltIn = true
    };

    public static CompareTypeGroup New { get; } = new()
    {
        Name = NewName,
        FilterText = string.Empty,
        IsCreateNew = true
    };

    public static List<CompareTypeGroup> CreateDisplayList(IEnumerable<CompareTypeGroup>? customTypes)
    {
        var list = new List<CompareTypeGroup> { All, Code };
        list.AddRange(CreateCustomList(customTypes));
        list.Add(New);
        return list;
    }

    public static List<CompareTypeGroup> CreateCustomList(IEnumerable<CompareTypeGroup>? customTypes)
    {
        var list = new List<CompareTypeGroup>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            AllName,
            CodeName,
            NewName
        };

        foreach (var candidate in customTypes ?? [])
        {
            string name = (candidate.Name ?? string.Empty).Trim();
            if (name.Length == 0 || !names.Add(name))
            {
                continue;
            }

            list.Add(new CompareTypeGroup
            {
                Name = name,
                FilterText = NormalizeFilterText(candidate.FilterText)
            });
        }

        return list;
    }

    public static CompareTypeGroup? FindByName(IEnumerable<CompareTypeGroup> groups, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        string trimmed = name.Trim();
        return groups.FirstOrDefault(
            group => !group.IsCreateNew
                && string.Equals(group.Name, trimmed, StringComparison.OrdinalIgnoreCase));
    }

    public static CompareTypeGroup? FindByFilterText(IEnumerable<CompareTypeGroup> groups, string? filterText)
    {
        string normalized = NormalizeFilterText(filterText);
        return groups.FirstOrDefault(
            group => !group.IsCreateNew
                && string.Equals(NormalizeFilterText(group.FilterText), normalized, StringComparison.OrdinalIgnoreCase));
    }

    public static string NormalizeFilterText(string? text)
    {
        var suffixes = FileFilter.ParseSuffixes(text, out bool includesAll);
        return includesAll || suffixes.Count == 0 ? "*" : FileFilter.FormatSuffixes(suffixes);
    }

    public static bool IsReservedName(string name)
    {
        string trimmed = name.Trim();
        return string.Equals(AllName, trimmed, StringComparison.OrdinalIgnoreCase)
            || string.Equals(CodeName, trimmed, StringComparison.OrdinalIgnoreCase)
            || string.Equals(NewName, trimmed, StringComparison.OrdinalIgnoreCase);
    }

    public static string CreateUniqueName(IEnumerable<CompareTypeGroup> groups, string baseName)
    {
        var names = new HashSet<string>(
            groups.Select(group => group.Name),
            StringComparer.OrdinalIgnoreCase);
        if (!names.Contains(baseName))
        {
            return baseName;
        }

        for (int i = 2; ; i++)
        {
            string candidate = $"{baseName} {i}";
            if (!names.Contains(candidate))
            {
                return candidate;
            }
        }
    }
}
