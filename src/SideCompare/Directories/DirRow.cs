using System.Windows;

namespace SideCompare.Directories;

public sealed class DirRow
{
    public DirRow(DirItem item, int depth, bool isExpanded)
    {
        Item = item;
        Depth = depth;
        IsExpanded = isExpanded;
        Indent = new Thickness(depth * 16 + 4, 0, 0, 0);
    }

    public DirItem Item { get; }
    public int Depth { get; }
    public bool IsExpanded { get; }
    public ItemStatus Status => Item.Status;
    public bool IsDirectory => Item.IsDirectory;

    public Thickness Indent { get; }
    public bool HasChevron => Item.IsDirectory && Item.Children.Count > 0;
    public string Chevron => HasChevron ? (IsExpanded ? "\u25BE" : "\u25B8") : string.Empty;
    public string LeftChevron => HasLeft ? Chevron : string.Empty;
    public string RightChevron => HasRight ? Chevron : string.Empty;

    public bool HasLeft => Item.Left != null;
    public bool HasRight => Item.Right != null;
    public bool LeftIsDirectory => Item.Left?.IsDirectory ?? false;
    public bool RightIsDirectory => Item.Right?.IsDirectory ?? false;

    public string LeftName => Item.Left?.Name ?? string.Empty;
    public string RightName => Item.Right?.Name ?? string.Empty;
    public string LeftSize => Item.Left is { IsDirectory: false } left ? DirectoryFormat.Size(left.Size) : string.Empty;
    public string RightSize => Item.Right is { IsDirectory: false } right ? DirectoryFormat.Size(right.Size) : string.Empty;
    public string LeftTime => Item.Left == null ? string.Empty : Item.Left.ModifiedLocal.ToString("yyyy-MM-dd HH:mm");
    public string RightTime => Item.Right == null ? string.Empty : Item.Right.ModifiedLocal.ToString("yyyy-MM-dd HH:mm");
    public string LeftFullPath => Item.Left?.FullPath ?? string.Empty;
    public string RightFullPath => Item.Right?.FullPath ?? string.Empty;

    public bool CanCompareAsFiles => !Item.IsDirectory && Item.Left != null && Item.Right != null;
}

public static class DirRowBuilder
{
    public static List<DirRow> Flatten(
        DirItem root,
        ISet<string> expanded,
        bool onlyDifferences,
        int maxRows = 200_000)
    {
        var rows = new List<DirRow>(Math.Min(root.Children.Count * 2, 4096));
        foreach (var child in root.Children)
        {
            Walk(child, 0);
        }

        return rows;

        void Walk(DirItem item, int depth)
        {
            if (rows.Count >= maxRows)
            {
                return;
            }

            if (onlyDifferences && item.Status == ItemStatus.Same)
            {
                return;
            }

            bool expandedHere = item.IsDirectory
                && item.Children.Count > 0
                && expanded.Contains(item.RelativePath);
            rows.Add(new DirRow(item, depth, expandedHere));

            if (expandedHere)
            {
                foreach (var child in item.Children)
                {
                    Walk(child, depth + 1);
                }
            }
        }
    }

    public static void CollectDirectories(DirItem node, ISet<string> target)
    {
        foreach (var child in node.Children)
        {
            if (child.IsDirectory && child.Children.Count > 0)
            {
                target.Add(child.RelativePath);
                CollectDirectories(child, target);
            }
        }
    }
}
