namespace SideCompare.Directories;

public static class DirectoryExclusions
{
    private static readonly HashSet<string> ExcludedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".svn",
        "_svn",
        ".git",
        ".hg",
        ".bzr",
        "CVS",
        "Library"
    };

    public static bool IsExcluded(string name) => ExcludedNames.Contains(name);
}
