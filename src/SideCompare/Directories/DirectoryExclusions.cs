using System.IO.Enumeration;

namespace SideCompare.Directories;

public static class DirectoryExclusions
{
    public const string DotPrefixRule = ".*";

    private static readonly HashSet<string> VersionControlNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".svn",
        "_svn",
        ".git",
        ".hg",
        ".bzr",
        "CVS"
    };

    public static List<DirectoryExclusionRule> CreateDefaultRules()
    {
        return
        [
            new DirectoryExclusionRule { Name = ".svn", Scope = ExclusionScope.AnyDepth },
            new DirectoryExclusionRule { Name = "_svn", Scope = ExclusionScope.AnyDepth },
            new DirectoryExclusionRule { Name = ".git", Scope = ExclusionScope.AnyDepth },
            new DirectoryExclusionRule { Name = ".hg", Scope = ExclusionScope.AnyDepth },
            new DirectoryExclusionRule { Name = ".bzr", Scope = ExclusionScope.AnyDepth },
            new DirectoryExclusionRule { Name = "CVS", Scope = ExclusionScope.AnyDepth },
            new DirectoryExclusionRule { Name = DotPrefixRule, Scope = ExclusionScope.AnyDepth },
            new DirectoryExclusionRule { Name = "Library", Scope = ExclusionScope.UnityProjectRoot },
            new DirectoryExclusionRule { Name = "Temp", Scope = ExclusionScope.UnityProjectRoot }
        ];
    }

    public static List<DirectoryExclusionRule> Normalize(IEnumerable<DirectoryExclusionRule>? rules)
    {
        if (rules == null)
        {
            return CreateDefaultRules();
        }

        var result = new List<DirectoryExclusionRule>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in rules)
        {
            if (rule == null)
            {
                continue;
            }

            string name = rule.Name?.Trim() ?? string.Empty;
            if (name.Length == 0
                || name.IndexOfAny(['\\', '/']) >= 0
                || !seen.Add(name))
            {
                continue;
            }

            result.Add(new DirectoryExclusionRule
            {
                Name = name,
                Scope = rule.Scope
            });
        }

        return result;
    }

    public static List<DirectoryExclusionRule> EnsureRule(
        IEnumerable<DirectoryExclusionRule>? rules,
        string name,
        ExclusionScope scope = ExclusionScope.AnyDepth)
    {
        var result = Normalize(rules);
        if (result.Any(rule => string.Equals(rule.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            return result;
        }

        result.Add(new DirectoryExclusionRule { Name = name, Scope = scope });
        return result;
    }

    public static bool MatchesName(string ruleName, string name)
    {
        if (string.IsNullOrEmpty(ruleName) || string.IsNullOrEmpty(name))
        {
            return false;
        }

        if (ruleName.IndexOfAny(['*', '?']) < 0)
        {
            return string.Equals(ruleName, name, StringComparison.OrdinalIgnoreCase);
        }

        return FileSystemName.MatchesSimpleExpression(ruleName, name, ignoreCase: true);
    }

    public static FilteredReason GetReason(string name)
    {
        if (name.Equals("Library", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Temp", StringComparison.OrdinalIgnoreCase))
        {
            return FilteredReason.UnityCache;
        }

        if (VersionControlNames.Contains(name))
        {
            return FilteredReason.VersionControl;
        }

        return name == DotPrefixRule
            ? FilteredReason.DotPrefixed
            : FilteredReason.Custom;
    }
}
