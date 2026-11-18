using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using SideCompare.Directories;
using SideCompare.ViewModels;

namespace SideCompare;

public partial class MainWindow : Window
{
    private static readonly Brush SuccessBrush = CreateBrush(0x1F, 0x9D, 0x55);
    private static readonly Brush WarningBrush = CreateBrush(0xB4, 0x7A, 0x00);
    private static readonly Brush ErrorBrush = CreateBrush(0xD1, 0x3B, 0x44);
    private static readonly Brush NeutralBrush = CreateBrush(0x6B, 0x72, 0x80);

    private readonly DirectoryViewModel _vm = new();
    private readonly AppSettings _settings;
    private readonly HashSet<string> _expanded = new(StringComparer.OrdinalIgnoreCase);
    private DirectoryDiffResult? _result;
    private CancellationTokenSource? _cts;
    private bool _syncingScroll;
    private bool _syncingSelection;
    private bool _resetPending;
    private string _lastLeftRoot = string.Empty;
    private string _lastRightRoot = string.Empty;
    private List<CompareTypeProfile> _customTypes = [];
    private bool _syncingCompareType;

    public MainWindow()
    {
        _settings = AppSettings.Load();
        InitializeComponent();
        DataContext = _vm;

        _vm.OnlyDifferences = _settings.OnlyDifferences;
        _vm.FilterText = _settings.FilterText ?? FileFilter.DefaultText;
        _customTypes = CompareTypeCatalog.CreateCustomList(_settings.CustomCompareTypes);
        RefreshCompareTypes(_settings.SelectedCompareType);
        _vm.LeftPath = _settings.LeftFolder ?? string.Empty;
        _vm.RightPath = _settings.RightFolder ?? string.Empty;

        Width = Math.Max(MinWidth, _settings.Width);
        Height = Math.Max(MinHeight, _settings.Height);
        if (_settings.Maximized)
        {
            WindowState = WindowState.Maximized;
        }

        Loaded += OnLoaded;
    }

    public MainWindow(string? leftFolder, string? rightFolder)
        : this()
    {
        if (!string.IsNullOrWhiteSpace(leftFolder))
        {
            _vm.LeftPath = leftFolder;
        }

        if (!string.IsNullOrWhiteSpace(rightFolder))
        {
            _vm.RightPath = rightFolder;
        }
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_vm.LeftPath) && !string.IsNullOrWhiteSpace(_vm.RightPath))
        {
            await CompareAsync();
        }
        else
        {
            SetIdleState();
        }

        _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => LeftList.Focus()));
    }

    private void SetIdleState()
    {
        SetStatus("选择左右两个目录开始对比", NeutralBrush);
        _vm.DetailText = string.Empty;
        _vm.ShowEmptyNotice = true;
        _vm.EmptyNotice = "左侧选一个目录，右侧选一个目录，然后开始对比";
    }

    private async Task CompareAsync()
    {
        string left = _vm.LeftPath.Trim();
        string right = _vm.RightPath.Trim();
        if (left.Length == 0 || right.Length == 0)
        {
            SetStatus("请先选择左右两个目录", NeutralBrush);
            return;
        }

        if (!Directory.Exists(left))
        {
            SetStatus("左侧目录不存在：" + left, ErrorBrush);
            ShowErrorNotice("左侧目录不存在");
            return;
        }

        if (!Directory.Exists(right))
        {
            SetStatus("右侧目录不存在：" + right, ErrorBrush);
            ShowErrorNotice("右侧目录不存在");
            return;
        }

        _cts?.Cancel();
        _cts?.Dispose();
        var cts = new CancellationTokenSource();
        _cts = cts;

        if (!string.Equals(left, _lastLeftRoot, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(right, _lastRightRoot, StringComparison.OrdinalIgnoreCase))
        {
            _expanded.Clear();
        }

        _result = null;
        _vm.Rows = Array.Empty<DirRow>();
        _vm.IsBusy = true;
        _vm.ShowEmptyNotice = false;
        _vm.DetailText = string.Empty;
        SetStatus("正在扫描目录…", NeutralBrush);

        try
        {
            var progress = new Progress<DirectoryCompareProgress>(p =>
            {
                if (!ReferenceEquals(_cts, cts))
                {
                    return;
                }

                _vm.DetailText = p.Total > 0
                    ? $"{p.Stage} {p.Done:N0} / {p.Total:N0}"
                    : $"{p.Stage}已扫描 {p.Done:N0} 个文件夹";
            });

            string leftRoot = left;
            string rightRoot = right;
            var filter = FileFilter.Parse(_vm.FilterText);
            var result = await Task.Run(
                () => DirectoryDiff.Compare(leftRoot, rightRoot, filter, progress, cts.Token),
                cts.Token);

            if (cts.IsCancellationRequested)
            {
                return;
            }

            ApplyResult(result, leftRoot, rightRoot);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            SetStatus("对比失败：" + ex.Message, ErrorBrush);
            ShowErrorNotice(ex.Message);
        }
        finally
        {
            if (ReferenceEquals(_cts, cts))
            {
                _vm.IsBusy = false;
            }
        }
    }

    private void ApplyResult(DirectoryDiffResult result, string leftRoot, string rightRoot)
    {
        _result = result;
        _lastLeftRoot = leftRoot;
        _lastRightRoot = rightRoot;

        var stats = result.Stats;
        _vm.LeftTitle = GetFolderTitle(leftRoot);
        _vm.RightTitle = GetFolderTitle(rightRoot);
        _vm.LeftMeta = $"{stats.LeftFileCount:N0} 个文件 · {DirectoryFormat.Size(stats.LeftBytes)}";
        _vm.RightMeta = $"{stats.RightFileCount:N0} 个文件 · {DirectoryFormat.Size(stats.RightBytes)}";

        RebuildRows();

        if (stats.LeftFileCount + stats.RightFileCount == 0
            && !FileFilter.Parse(_vm.FilterText).IncludesAll)
        {
            SetStatus("当前比对类型下没有文件", WarningBrush);
        }
        else if (stats.ChangedFiles == 0 && stats.ScanErrors == 0)
        {
            SetStatus("两个目录内容一致", SuccessBrush);
        }
        else if (stats.ChangedFiles == 0)
        {
            SetStatus($"{stats.ScanErrors:N0} 个目录无法读取，结果不完整", WarningBrush);
        }
        else
        {
            SetStatus($"{stats.ChangedFiles:N0} 个文件存在差异", WarningBrush);
        }

        string detail = $"左独有 {stats.LeftOnlyFiles:N0} · 右独有 {stats.RightOnlyFiles:N0} · "
            + $"内容不同 {stats.DifferentFiles:N0} · 相同 {stats.SameFiles:N0} · {stats.ElapsedMs:N0} ms";
        if (stats.CompareErrors > 0)
        {
            detail += $" · {stats.CompareErrors:N0} 个文件无法读取";
        }

        if (stats.ScanErrors > 0)
        {
            detail += $" · {stats.ScanErrors:N0} 个目录无法读取";
        }

        _vm.DetailText = detail;

        _resetPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(ResetScroll));
    }

    private void RebuildRows(string? selectPath = null)
    {
        if (_result == null)
        {
            _vm.Rows = Array.Empty<DirRow>();
            return;
        }

        var rows = DirRowBuilder.Flatten(_result.Root, _expanded, _vm.OnlyDifferences);
        _vm.Rows = rows;

        if (rows.Count == 0)
        {
            _vm.ShowEmptyNotice = true;
            _vm.EmptyNotice = _result.Stats.ChangedFiles == 0 ? "两个目录内容一致" : "没有可显示的差异";
        }
        else
        {
            _vm.ShowEmptyNotice = false;
        }

        if (selectPath == null)
        {
            return;
        }

        int index = IndexOfRow(rows, selectPath);
        if (index < 0)
        {
            return;
        }

        _syncingSelection = true;
        try
        {
            LeftList.SelectedIndex = index;
            RightList.SelectedIndex = index;
        }
        finally
        {
            _syncingSelection = false;
        }

        LeftList.ScrollIntoView(rows[index]);
        RightList.ScrollIntoView(rows[index]);
    }

    private static int IndexOfRow(IReadOnlyList<DirRow> rows, string relativePath)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            if (string.Equals(rows[i].Item.RelativePath, relativePath, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private void ResetScroll()
    {
        _resetPending = false;
        _syncingScroll = true;
        try
        {
            FindScrollViewer(LeftList)?.ScrollToVerticalOffset(0);
            FindScrollViewer(RightList)?.ScrollToVerticalOffset(0);
        }
        finally
        {
            _syncingScroll = false;
        }
    }

    private static string GetFolderTitle(string path)
    {
        string trimmed = path.TrimEnd('\\', '/');
        if (trimmed.Length == 0)
        {
            return path;
        }

        string name = Path.GetFileName(trimmed);
        return name.Length == 0 ? trimmed : name;
    }

    private void ShowErrorNotice(string message)
    {
        _vm.ShowEmptyNotice = true;
        _vm.EmptyNotice = message;
    }

    private void SetStatus(string text, Brush brush)
    {
        _vm.StatusText = text;
        _vm.StatusColor = brush;
    }

    private async void BrowseLeft_Click(object sender, RoutedEventArgs e)
    {
        string? path = PickFolder("选择左侧目录", _vm.LeftPath);
        if (path != null)
        {
            _vm.LeftPath = path;
            await CompareAsync();
        }
    }

    private async void BrowseRight_Click(object sender, RoutedEventArgs e)
    {
        string? path = PickFolder("选择右侧目录", _vm.RightPath);
        if (path != null)
        {
            _vm.RightPath = path;
            await CompareAsync();
        }
    }

    private string? PickFolder(string title, string currentPath)
    {
        var dialog = new OpenFolderDialog
        {
            Title = title,
            Multiselect = false
        };

        if (Directory.Exists(currentPath))
        {
            dialog.InitialDirectory = currentPath;
        }

        return dialog.ShowDialog(this) == true ? dialog.FolderName : null;
    }

    private async void Compare_Click(object sender, RoutedEventArgs e)
    {
        await CompareAsync();
    }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        RebuildRows();
    }

    private async void Swap_Click(object sender, RoutedEventArgs e)
    {
        (_vm.LeftPath, _vm.RightPath) = (_vm.RightPath, _vm.LeftPath);
        if (!string.IsNullOrWhiteSpace(_vm.LeftPath) && !string.IsNullOrWhiteSpace(_vm.RightPath))
        {
            await CompareAsync();
        }
    }

    private void ExpandAll_Click(object sender, RoutedEventArgs e)
    {
        if (_result == null)
        {
            return;
        }

        DirRowBuilder.CollectDirectories(_result.Root, _expanded);
        RebuildRows();
    }

    private void CollapseAll_Click(object sender, RoutedEventArgs e)
    {
        _expanded.Clear();
        RebuildRows();
    }

    private void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBox list)
        {
            return;
        }

        var container = ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) as ListBoxItem;
        if (container?.DataContext is not DirRow row)
        {
            return;
        }

        ActivateRow(row);
        e.Handled = true;
    }

    private void List_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not ListBox list || list.SelectedItem is not DirRow row)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter:
                ActivateRow(row);
                e.Handled = true;
                break;
            case Key.Space when row.IsDirectory:
                ToggleExpanded(row.Item);
                e.Handled = true;
                break;
            case Key.Right when row.IsDirectory && row.Item.HasChildren && !row.IsExpanded:
                ToggleExpanded(row.Item);
                e.Handled = true;
                break;
            case Key.Left when row.IsDirectory:
                if (row.IsExpanded)
                {
                    ToggleExpanded(row.Item);
                }
                else
                {
                    SelectParent(row.Item);
                }

                e.Handled = true;
                break;
        }
    }

    private void SelectParent(DirItem item)
    {
        int slash = item.RelativePath.LastIndexOf('/');
        if (slash <= 0)
        {
            return;
        }

        RebuildRows(item.RelativePath[..slash]);
    }

    private void ActivateRow(DirRow row)
    {
        if (row.IsDirectory)
        {
            if (row.Item.HasChildren)
            {
                ToggleExpanded(row.Item);
            }

            return;
        }

        if (row.CanCompareAsFiles)
        {
            var window = new FileCompareWindow(row.LeftFullPath, row.RightFullPath)
            {
                Owner = this,
                Title = $"{row.Item.Name} — 文件对比"
            };
            window.Show();
            return;
        }

        SetStatus("该文件只存在于一侧，无法做内容对比", NeutralBrush);
    }

    private void ToggleExpanded(DirItem item)
    {
        if (!_expanded.Add(item.RelativePath))
        {
            _expanded.Remove(item.RelativePath);
        }

        RebuildRows(item.RelativePath);
    }

    private void LeftList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection)
        {
            return;
        }

        _syncingSelection = true;
        try
        {
            if (RightList.SelectedIndex != LeftList.SelectedIndex)
            {
                RightList.SelectedIndex = LeftList.SelectedIndex;
            }
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    private void RightList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection)
        {
            return;
        }

        _syncingSelection = true;
        try
        {
            if (LeftList.SelectedIndex != RightList.SelectedIndex)
            {
                LeftList.SelectedIndex = RightList.SelectedIndex;
            }
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    private void List_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_syncingScroll || _resetPending)
        {
            return;
        }

        if (e.VerticalChange == 0 && e.ExtentHeightChange == 0)
        {
            return;
        }

        if (sender is not ListBox source)
        {
            return;
        }

        var target = ReferenceEquals(source, LeftList) ? RightList : LeftList;
        var sourceScroll = FindScrollViewer(source);
        var targetScroll = FindScrollViewer(target);
        if (sourceScroll == null || targetScroll == null)
        {
            return;
        }

        if (Math.Abs(sourceScroll.VerticalOffset - targetScroll.VerticalOffset) < 0.5)
        {
            return;
        }

        _syncingScroll = true;
        try
        {
            targetScroll.ScrollToVerticalOffset(sourceScroll.VerticalOffset);
        }
        finally
        {
            _syncingScroll = false;
        }
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        if (root is ScrollViewer viewer)
        {
            return viewer;
        }

        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var found = FindScrollViewer(VisualTreeHelper.GetChild(root, i));
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    private void PathBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = CompareAsync();
        }
    }

    private void FilterBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = CompareAsync();
        }
    }

    private void RefreshCompareTypes(string? preferredName)
    {
        var items = CompareTypeCatalog.CreateDisplayList(_customTypes);
        _syncingCompareType = true;
        try
        {
            CompareTypeBox.ItemsSource = items;
            var selected = CompareTypeCatalog.FindByName(items, preferredName);
            if (selected == null || !SamePatterns(selected.Patterns, _vm.FilterText))
            {
                selected = CompareTypeCatalog.FindByPatterns(items, _vm.FilterText);
            }

            CompareTypeBox.SelectedItem = selected ?? CompareTypeCatalog.Custom;
        }
        finally
        {
            _syncingCompareType = false;
        }

        UpdateCompareTypeActions();
    }

    private void CompareType_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingCompareType || CompareTypeBox.SelectedItem is not CompareTypeProfile profile)
        {
            UpdateCompareTypeActions();
            return;
        }

        if (profile.IsCustomPlaceholder)
        {
            UpdateCompareTypeActions();
            FilterBox.Focus();
            FilterBox.SelectAll();
            return;
        }

        _settings.SelectedCompareType = profile.Name;
        if (!SamePatterns(profile.Patterns, _vm.FilterText))
        {
            ApplyCompareType(profile);
            return;
        }

        UpdateCompareTypeActions();
    }

    private void ApplyCompareType(CompareTypeProfile profile)
    {
        _syncingCompareType = true;
        try
        {
            _vm.FilterText = profile.Patterns;
            if (CompareTypeBox.ItemsSource is IEnumerable<CompareTypeProfile> items)
            {
                CompareTypeBox.SelectedItem = CompareTypeCatalog.FindByName(items, profile.Name) ?? profile;
            }

            _settings.SelectedCompareType = profile.Name;
        }
        finally
        {
            _syncingCompareType = false;
        }

        UpdateCompareTypeActions();
        _ = CompareAsync();
    }

    private void FilterBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_syncingCompareType || !IsLoaded
            || CompareTypeBox.ItemsSource is not IEnumerable<CompareTypeProfile> items)
        {
            return;
        }

        var match = CompareTypeCatalog.FindByPatterns(items, FilterBox.Text);
        _syncingCompareType = true;
        try
        {
            CompareTypeBox.SelectedItem = match ?? CompareTypeCatalog.Custom;
        }
        finally
        {
            _syncingCompareType = false;
        }

        UpdateCompareTypeActions();
    }

    private void UpdateCompareTypeActions()
    {
        if (DeleteTypeButton == null)
        {
            return;
        }

        DeleteTypeButton.IsEnabled = CompareTypeBox.SelectedItem is CompareTypeProfile profile
            && !profile.BuiltIn
            && !profile.IsCustomPlaceholder;
    }

    private static bool SamePatterns(string? left, string? right)
    {
        return string.Equals(
            (left ?? string.Empty).Trim(),
            (right ?? string.Empty).Trim(),
            StringComparison.OrdinalIgnoreCase);
    }

    private void FilterDefault_Click(object sender, RoutedEventArgs e)
    {
        ApplyCompareType(CompareTypeCatalog.Code);
    }

    private void FilterAll_Click(object sender, RoutedEventArgs e)
    {
        ApplyCompareType(CompareTypeCatalog.All);
    }

    private void FilterSave_Click(object sender, RoutedEventArgs e)
    {
        string patterns = _vm.FilterText.Trim();
        if (patterns.Length == 0)
        {
            MessageBox.Show(this, "比对规则不能为空。填 * 表示比对全部文件。",
                "保存比对类型", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        string suggested = CompareTypeBox.SelectedItem is CompareTypeProfile selected
            && !selected.BuiltIn
            && !selected.IsCustomPlaceholder
            ? selected.Name
            : "我的类型";
        var dialog = new CompareTypeNameWindow(
            suggested,
            CompareTypeCatalog.BuiltIns.Select(profile => profile.Name))
        {
            Owner = this
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        string name = dialog.TypeName;
        var existing = _customTypes.FirstOrDefault(
            profile => string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            var answer = MessageBox.Show(
                this,
                $"已存在自定义类型「{existing.Name}」，是否用当前规则覆盖？",
                "保存比对类型",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            existing.Patterns = patterns;
        }
        else
        {
            _customTypes.Add(new CompareTypeProfile { Name = name, Patterns = patterns });
        }

        PersistCompareTypes(name);
        RefreshCompareTypes(name);
        SetStatus($"已保存比对类型「{name}」", NeutralBrush);
    }

    private void FilterDelete_Click(object sender, RoutedEventArgs e)
    {
        if (CompareTypeBox.SelectedItem is not CompareTypeProfile profile
            || profile.BuiltIn
            || profile.IsCustomPlaceholder)
        {
            return;
        }

        var answer = MessageBox.Show(
            this,
            $"删除自定义比对类型「{profile.Name}」？",
            "删除比对类型",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        _customTypes.RemoveAll(
            candidate => string.Equals(candidate.Name, profile.Name, StringComparison.OrdinalIgnoreCase));
        PersistCompareTypes(null);
        RefreshCompareTypes(null);
        SetStatus($"已删除比对类型「{profile.Name}」", NeutralBrush);
    }

    private void PersistCompareTypes(string? selectedName)
    {
        _settings.CustomCompareTypes = _customTypes.Select(profile => profile.Clone()).ToList();
        _settings.SelectedCompareType = selectedName;
        _settings.FilterText = _vm.FilterText;
        _settings.Save();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        ModifierKeys modifiers = Keyboard.Modifiers;

        if (e.Key == Key.F5)
        {
            e.Handled = true;
            _ = CompareAsync();
            return;
        }

        if (modifiers == ModifierKeys.Control && (e.Key == Key.D1 || e.Key == Key.NumPad1))
        {
            e.Handled = true;
            BrowseLeft_Click(sender, e);
            return;
        }

        if (modifiers == ModifierKeys.Control && (e.Key == Key.D2 || e.Key == Key.NumPad2))
        {
            e.Handled = true;
            BrowseRight_Click(sender, e);
            return;
        }

        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.S)
        {
            e.Handled = true;
            Swap_Click(sender, e);
        }
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Pane_DragOver(object sender, DragEventArgs e)
    {
        Window_DragOver(sender, e);
    }

    private async void LeftPane_Drop(object sender, DragEventArgs e)
    {
        string? folder = ToFolder(GetFirstFile(e));
        if (folder == null)
        {
            return;
        }

        e.Handled = true;
        _vm.LeftPath = folder;
        await CompareAsync();
    }

    private async void RightPane_Drop(object sender, DragEventArgs e)
    {
        string? folder = ToFolder(GetFirstFile(e));
        if (folder == null)
        {
            return;
        }

        e.Handled = true;
        _vm.RightPath = folder;
        await CompareAsync();
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0)
        {
            return;
        }

        e.Handled = true;
        if (files.Length >= 2)
        {
            string? left = ToFolder(files[0]);
            string? right = ToFolder(files[1]);
            if (left != null && right != null)
            {
                _vm.LeftPath = left;
                _vm.RightPath = right;
            }
        }
        else
        {
            string? folder = ToFolder(files[0]);
            if (folder == null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(_vm.LeftPath))
            {
                _vm.LeftPath = folder;
            }
            else
            {
                _vm.RightPath = folder;
            }
        }

        await CompareAsync();
    }

    private static string? ToFolder(string? path)
    {
        if (path == null)
        {
            return null;
        }

        if (Directory.Exists(path))
        {
            return path;
        }

        return File.Exists(path) ? Path.GetDirectoryName(path) : null;
    }

    private static string? GetFirstFile(DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            return files[0];
        }

        return null;
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        _cts?.Cancel();

        _settings.LeftFolder = _vm.LeftPath;
        _settings.RightFolder = _vm.RightPath;
        _settings.OnlyDifferences = _vm.OnlyDifferences;
        _settings.FilterText = _vm.FilterText;
        _settings.CustomCompareTypes = _customTypes.Select(profile => profile.Clone()).ToList();
        _settings.SelectedCompareType = CompareTypeBox.SelectedItem is CompareTypeProfile selected
            && !selected.IsCustomPlaceholder
            ? selected.Name
            : null;
        _settings.Maximized = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal)
        {
            _settings.Width = Width;
            _settings.Height = Height;
        }

        _settings.Save();
    }

    private static Brush CreateBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
