using System.Windows;
using SideCompare.Directories;

namespace SideCompare;

public partial class FilteredItemsWindow : Window
{
    private readonly IReadOnlyList<FilteredItem> _items;
    private IReadOnlyList<DirectoryExclusionRule> _rules;
    private readonly HashSet<string> _restoredPaths = new(StringComparer.OrdinalIgnoreCase);

    public FilteredItemsWindow(
        IReadOnlyList<FilteredItem> items,
        int filteredFileCount,
        IEnumerable<DirectoryExclusionRule> rules,
        bool hasRestoredPaths)
    {
        _items = items;
        _rules = DirectoryExclusions.Normalize(rules).Select(rule => rule.Clone()).ToList();
        InitializeComponent();
        ColorTheme.AttachWindow(this);

        ItemsList.ItemsSource = items;

        int versionControl = items.Count(item => item.Reason == FilteredReason.VersionControl);
        int unityCache = items.Count(item => item.Reason == FilteredReason.UnityCache);
        int dotPrefixed = items.Count(item => item.Reason == FilteredReason.DotPrefixed);
        int custom = items.Count(item => item.Reason == FilteredReason.Custom);
        int directories = items.Count(item => item.IsDirectory);
        int files = items.Count - directories;
        SummaryText.Text = $"共 {items.Count:N0} 个项目（目录 {directories:N0} · 文件 {files:N0}）"
            + $" · 版本库目录 {versionControl:N0} · Unity 缓存目录 {unityCache:N0}";
        if (dotPrefixed > 0)
        {
            SummaryText.Text += $" · 点号开头 {dotPrefixed:N0}";
        }

        if (custom > 0)
        {
            SummaryText.Text += $" · 自定义规则 {custom:N0}";
        }

        if (filteredFileCount > 0)
        {
            SummaryText.Text += $" · 另有 {filteredFileCount:N0} 个文件因类型不匹配被跳过";
        }

        if (items.Count == 0)
        {
            ItemsList.Visibility = Visibility.Collapsed;
            CopyButton.IsEnabled = false;
            EmptyText.Visibility = Visibility.Visible;
        }

        ClearRestoredButton.IsEnabled = hasRestoredPaths;
    }

    public IReadOnlyList<DirectoryExclusionRule>? UpdatedRules { get; private set; }

    public IReadOnlyCollection<string> RestoredPaths => _restoredPaths;

    public bool ClearRestored { get; private set; }

    private void ItemsList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        RestoreButton.IsEnabled = ItemsList.SelectedItem is FilteredItem;
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (ItemsList.SelectedItem is not FilteredItem item)
        {
            return;
        }

        RestoreItem(item);
    }

    private void ClearRestored_Click(object sender, RoutedEventArgs e)
    {
        ClearRestored = true;
        DialogResult = true;
    }

    private void RestoreRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: FilteredItem item })
        {
            RestoreItem(item);
        }
    }

    private void EditRuleRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: FilteredItem item })
        {
            return;
        }

        if (FindRule(item.Name) == null)
        {
            MessageBox.Show(
                this,
                $"找不到与「{item.Name}」匹配的过滤规则，可能规则已被修改。\n可以点「恢复」让该项目重新参与对比。",
                "文件/目录过滤规则",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        OpenRules(item.Name);
    }

    private void DeleteRuleRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: FilteredItem item })
        {
            return;
        }

        var rule = FindRule(item.Name);
        if (rule == null)
        {
            MessageBox.Show(
                this,
                $"找不到与「{item.Name}」匹配的过滤规则，可能规则已被修改。\n可以点「恢复」让该项目重新参与对比。",
                "文件/目录过滤规则",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        string scope = rule.Scope == ExclusionScope.UnityProjectRoot
            ? "仅 Unity 项目根目录"
            : "任意层级";
        var answer = MessageBox.Show(
            this,
            $"确定删除规则「{rule.Name}」（{scope}）吗？\n\n"
            + "删除后，符合该规则的文件和目录都会重新参与对比，而不只是当前这一行。",
            "删除过滤规则",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        _rules = _rules
            .Where(existing => !string.Equals(existing.Name, rule.Name, StringComparison.OrdinalIgnoreCase))
            .ToList();
        UpdatedRules = _rules.Select(existing => existing.Clone()).ToList();
        DialogResult = true;
    }

    private void EditRules_Click(object sender, RoutedEventArgs e)
    {
        string? preferredRule = (ItemsList.SelectedItem as FilteredItem)?.Name;
        OpenRules(preferredRule);
    }

    private void OpenRules(string? preferredRule)
    {
        var window = new ExclusionRulesWindow(_rules, preferredRule)
        {
            Owner = this
        };

        if (window.ShowDialog() == true)
        {
            UpdatedRules = window.Rules;
            DialogResult = true;
        }
    }

    private void RestoreItem(FilteredItem item)
    {
        _restoredPaths.Add(item.RelativePath);
        DialogResult = true;
    }

    private DirectoryExclusionRule? FindRule(string name)
    {
        return _rules.FirstOrDefault(rule =>
                string.Equals(rule.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? _rules.FirstOrDefault(rule => DirectoryExclusions.MatchesName(rule.Name, name));
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetDataObject(string.Join(Environment.NewLine, _items.Select(item => item.RelativePath)), true);
            CopyButton.Content = "已复制";
        }
        catch (Exception)
        {
            CopyButton.Content = "复制失败";
        }
    }
}
