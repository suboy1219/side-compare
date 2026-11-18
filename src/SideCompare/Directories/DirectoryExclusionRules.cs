using System.Text.Json.Serialization;

namespace SideCompare.Directories;

public enum ExclusionScope
{
    AnyDepth,
    UnityProjectRoot
}

public sealed class DirectoryExclusionRule
{
    public string Name { get; set; } = string.Empty;
    public ExclusionScope Scope { get; set; }

    [JsonIgnore]
    public string ScopeText => Scope == ExclusionScope.UnityProjectRoot
        ? "仅 Unity 项目根目录"
        : "任意层级";

    public DirectoryExclusionRule Clone() => new()
    {
        Name = Name,
        Scope = Scope
    };
}

public sealed class DirectoryExclusionPolicy
{
    private readonly IReadOnlyList<DirectoryExclusionRule> _rules;
    private readonly HashSet<string> _restoredPaths;

    public DirectoryExclusionPolicy(
        IEnumerable<DirectoryExclusionRule>? rules,
        IEnumerable<string>? restoredPaths = null)
    {
        _rules = DirectoryExclusions.Normalize(rules);
        _restoredPaths = new HashSet<string>(
            restoredPaths ?? Array.Empty<string>(),
            StringComparer.OrdinalIgnoreCase);
    }

    public FilteredReason? Match(string name, Func<bool> isUnityProjectRoot)
    {
        foreach (var rule in _rules)
        {
            if (!DirectoryExclusions.MatchesName(rule.Name, name))
            {
                continue;
            }

            if (rule.Scope == ExclusionScope.AnyDepth
                || (rule.Scope == ExclusionScope.UnityProjectRoot && isUnityProjectRoot()))
            {
                return DirectoryExclusions.GetReason(rule.Name);
            }
        }

        return null;
    }

    public bool IsRestored(string relativePath) => _restoredPaths.Contains(relativePath);
}
