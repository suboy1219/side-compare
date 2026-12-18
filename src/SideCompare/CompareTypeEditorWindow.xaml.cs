using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using SideCompare.Directories;

namespace SideCompare;

public partial class CompareTypeEditorWindow : Window
{
    private static readonly char[] Separators = [';', ',', ' ', '\t', '\r', '\n'];

    private readonly ObservableCollection<string> _suffixes;
    private readonly HashSet<string> _reservedNames;
    private readonly string _originalName;

    public CompareTypeEditorWindow(
        string suggestedName,
        string filterText,
        bool startEmpty,
        bool canDelete,
        IEnumerable<string> reservedNames)
    {
        InitializeComponent();
        ColorTheme.AttachWindow(this);

        _originalName = suggestedName;
        _reservedNames = new HashSet<string>(reservedNames, StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<string> parsed;
        bool includesAll;
        if (startEmpty)
        {
            parsed = [];
            includesAll = false;
        }
        else
        {
            parsed = FileFilter.ParseSuffixes(filterText, out includesAll);
            if (parsed.Count == 0 && includesAll)
            {
                parsed = FileFilter.ParseSuffixes(FileFilter.DefaultText, out _);
            }
        }

        _suffixes = new ObservableCollection<string>(parsed);
        SuffixList.ItemsSource = _suffixes;
        AllFilesCheck.IsChecked = includesAll;
        NameBox.Text = suggestedName;
        DeleteTypeButton.Visibility = canDelete ? Visibility.Visible : Visibility.Collapsed;
        TitleText.Text = canDelete ? "编辑比对类型" : "新建比对类型";
        Title = TitleText.Text;

        InputBox.TextChanged += (_, _) => ShowError(null);
        NameBox.TextChanged += (_, _) => ShowError(null);
        UpdateStatus();

        Loaded += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(NameBox.Text))
            {
                NameBox.Focus();
            }
            else
            {
                InputBox.Focus();
            }
        };
    }

    public string TypeName => NameBox.Text.Trim();

    public string FilterText => AllFilesCheck.IsChecked == true
        ? "*"
        : FileFilter.FormatSuffixes(_suffixes);

    public bool DeleteRequested { get; private set; }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        AddInput();
    }

    private void InputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            AddInput();
        }
    }

    private void AddInput()
    {
        string text = InputBox.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        int added = 0;
        bool includesAll = false;
        string? invalid = null;
        foreach (string raw in text.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            string token = raw.Trim();
            if (token is "*" or "*.*")
            {
                includesAll = true;
                continue;
            }

            string? suffix = FileFilter.NormalizeSuffix(token);
            if (suffix == null)
            {
                invalid ??= token;
                continue;
            }

            if (_suffixes.Any(existing => string.Equals(existing, suffix, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            _suffixes.Add(suffix);
            added++;
        }

        InputBox.Clear();
        if (includesAll)
        {
            AllFilesCheck.IsChecked = true;
        }
        else if (added > 0)
        {
            AllFilesCheck.IsChecked = false;
        }

        if (invalid != null)
        {
            ShowError(added > 0
                ? $"已添加 {added} 个；无法识别“{invalid}”，请使用 cs、.cs 或 *.cs 格式"
                : $"无法识别“{invalid}”，请使用 cs、.cs 或 *.cs 格式");
        }
        else if (added == 0 && !includesAll)
        {
            ShowError("这些后缀已经在列表里了");
        }
        else
        {
            ShowError(null);
        }

        UpdateStatus();
        if (added > 0)
        {
            SuffixList.ScrollIntoView(_suffixes[^1]);
        }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        RemoveSelected();
    }

    private void SuffixList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete)
        {
            e.Handled = true;
            RemoveSelected();
        }
    }

    private void RemoveSelected()
    {
        var selected = SuffixList.SelectedItems.Cast<string>().ToArray();
        if (selected.Length == 0)
        {
            return;
        }

        foreach (string suffix in selected)
        {
            _suffixes.Remove(suffix);
        }

        ShowError(null);
        UpdateStatus();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        _suffixes.Clear();
        foreach (string suffix in FileFilter.ParseSuffixes(FileFilter.DefaultText, out _))
        {
            _suffixes.Add(suffix);
        }

        AllFilesCheck.IsChecked = false;
        ShowError(null);
        UpdateStatus();
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        _suffixes.Clear();
        AllFilesCheck.IsChecked = false;
        ShowError(null);
        UpdateStatus();
    }

    private void AllFiles_Changed(object sender, RoutedEventArgs e)
    {
        UpdateStatus();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        string name = TypeName;
        if (name.Length == 0)
        {
            ShowError("请输入类型名称");
            return;
        }

        if (_reservedNames.Contains(name))
        {
            ShowError("该名称已被其他比对类型使用");
            return;
        }

        if (AllFilesCheck.IsChecked != true && _suffixes.Count == 0)
        {
            ShowError("请至少添加一个后缀，或勾选「比对全部文件」");
            return;
        }

        DialogResult = true;
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(
            this,
            $"删除比对类型「{_originalName}」？",
            "删除比对类型",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        DeleteRequested = true;
        DialogResult = true;
    }

    private void UpdateStatus()
    {
        CountText.Text = AllFilesCheck.IsChecked == true
            ? "将比对全部文件"
            : $"共 {_suffixes.Count} 个后缀";
    }

    private void ShowError(string? message)
    {
        ErrorText.Text = message ?? string.Empty;
        ErrorText.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
    }
}
