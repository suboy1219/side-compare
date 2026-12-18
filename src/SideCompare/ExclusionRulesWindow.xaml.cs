using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using SideCompare.Directories;

namespace SideCompare;

public partial class ExclusionRulesWindow : Window
{
    private readonly ObservableCollection<DirectoryExclusionRule> _rules;

    public ExclusionRulesWindow(IEnumerable<DirectoryExclusionRule> rules, string? preferredName = null)
    {
        InitializeComponent();
        ColorTheme.AttachWindow(this);

        _rules = new ObservableCollection<DirectoryExclusionRule>(
            DirectoryExclusions.Normalize(rules).Select(rule => rule.Clone()));
        RulesList.ItemsSource = _rules;

        var selected = _rules.FirstOrDefault(rule =>
                string.Equals(rule.Name, preferredName, StringComparison.OrdinalIgnoreCase))
            ?? _rules.FirstOrDefault(rule =>
                DirectoryExclusions.MatchesName(rule.Name, preferredName ?? string.Empty))
            ?? _rules.FirstOrDefault();
        RulesList.SelectedItem = selected;
        if (selected == null)
        {
            ClearEditor();
        }
    }

    public IReadOnlyList<DirectoryExclusionRule> Rules { get; private set; } =
        Array.Empty<DirectoryExclusionRule>();

    private void RulesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RulesList.SelectedItem is not DirectoryExclusionRule rule)
        {
            return;
        }

        NameBox.Text = rule.Name;
        ScopeBox.SelectedIndex = rule.Scope == ExclusionScope.UnityProjectRoot ? 1 : 0;
        ShowError(null);
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadRule(out string name, out ExclusionScope scope, out string? error))
        {
            ShowError(error);
            return;
        }

        if (_rules.Any(rule => string.Equals(rule.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            ShowError("规则名称已存在。");
            return;
        }

        var created = new DirectoryExclusionRule { Name = name, Scope = scope };
        _rules.Add(created);
        RulesList.SelectedItem = created;
        ShowError(null);
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (RulesList.SelectedItem is not DirectoryExclusionRule rule)
        {
            ShowError("请先选择一条规则。");
            return;
        }

        if (!TryReadRule(out string name, out ExclusionScope scope, out string? error))
        {
            ShowError(error);
            return;
        }

        if (_rules.Any(item => !ReferenceEquals(item, rule)
                && string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            ShowError("规则名称已存在。");
            return;
        }

        rule.Name = name;
        rule.Scope = scope;
        RulesList.Items.Refresh();
        ShowError(null);
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        int index = RulesList.SelectedIndex;
        if (index < 0)
        {
            ShowError("请先选择一条规则。");
            return;
        }

        _rules.RemoveAt(index);
        if (_rules.Count > 0)
        {
            RulesList.SelectedIndex = Math.Min(index, _rules.Count - 1);
        }
        else
        {
            ClearEditor();
        }

        ShowError(null);
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        _rules.Clear();
        foreach (var rule in DirectoryExclusions.CreateDefaultRules())
        {
            _rules.Add(rule.Clone());
        }

        RulesList.SelectedIndex = 0;
        ShowError(null);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        Rules = _rules.Select(rule => rule.Clone()).ToList();
        DialogResult = true;
    }

    private bool TryReadRule(out string name, out ExclusionScope scope, out string? error)
    {
        name = NameBox.Text.Trim();
        scope = ScopeBox.SelectedIndex == 1
            ? ExclusionScope.UnityProjectRoot
            : ExclusionScope.AnyDepth;

        if (name.Length == 0)
        {
            error = "请输入文件或目录名称。";
            return false;
        }

        if (name.IndexOfAny(['\\', '/']) >= 0)
        {
            error = "只填写名称或通配符，不要带路径分隔符。";
            return false;
        }

        error = null;
        return true;
    }

    private void ClearEditor()
    {
        NameBox.Text = string.Empty;
        ScopeBox.SelectedIndex = 0;
    }

    private void ShowError(string? message)
    {
        ErrorText.Text = message ?? string.Empty;
        ErrorText.Visibility = string.IsNullOrEmpty(message)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }
}
