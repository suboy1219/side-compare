using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using SideCompare.Directories;
using SideCompare.Interop;
using SideCompare.ViewModels;

namespace SideCompare;

public partial class MainWindow : Window
{
    private readonly DirectoryViewModel _vm = new();
    private readonly AppSettings _settings;
    private StatusTone _statusTone = StatusTone.Neutral;
    private readonly HashSet<string> _expanded = new(StringComparer.OrdinalIgnoreCase);
    private DirectoryDiffResult? _result;
    private CancellationTokenSource? _cts;
    private CompareSpeedControl? _compareSpeed;
    private bool _syncingScroll;
    private bool _syncingSelection;
    private bool _resetPending;
    private string _lastLeftRoot = string.Empty;
    private string _lastRightRoot = string.Empty;
    private List<CompareTypeGroup> _customTypes = [];
    private List<DirectoryExclusionRule> _exclusionRules = [];
    private Dictionary<string, HashSet<string>> _restoredByPair =
        new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _restoredDirectories = new(StringComparer.OrdinalIgnoreCase);
    private bool _syncingCompareType;
    private List<string> _leftHistory = [];
    private List<string> _rightHistory = [];
    private DirRow? _pressedRow;
    private Point _pressedPoint;

    public MainWindow()
    {
        _settings = AppSettings.Load();
        InitializeComponent();
        ColorTheme.AttachWindow(this);
        ColorTheme.ThemeChanged += OnThemeChanged;
        SyncThemeButtons();
        DataContext = _vm;

        _vm.OnlyDifferences = _settings.OnlyDifferences;
        _vm.IsFullSpeed = _settings.FullSpeed;
        _vm.FilterText = _settings.FilterText ?? FileFilter.DefaultText;
        _customTypes = CompareTypeCatalog.CreateCustomList(_settings.CustomCompareTypes);
        _exclusionRules = DirectoryExclusions.Normalize(_settings.ExclusionRules);
        _restoredByPair = LoadRestoredDirectories(_settings.RestoredDirectories);
        _leftHistory = PathHistory.Create(_settings.LeftFolderHistory, _settings.LeftFolder);
        _rightHistory = PathHistory.Create(_settings.RightFolderHistory, _settings.RightFolder);
        InitializeCompareTypes();
        _vm.LeftPath = _settings.LeftFolder ?? string.Empty;
        _vm.RightPath = _settings.RightFolder ?? string.Empty;
        _vm.PropertyChanged += OnViewModelPropertyChanged;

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

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_vm.LeftPath) && !string.IsNullOrWhiteSpace(_vm.RightPath))
        {
            ResetResultForPendingCompare("目录已恢复，点击「对比分析」开始");
        }
        else
        {
            SetIdleState();
        }

        _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => LeftList.Focus()));
    }

    private void SetIdleState()
    {
        SetStatus("选择左右两个目录，然后点击「对比分析」", StatusTone.Neutral);
        _vm.DetailText = string.Empty;
        ResetCompareProgress();
        _vm.ShowEmptyNotice = true;
        _vm.EmptyNotice = "左侧选一个目录，右侧选一个目录，然后点击「对比分析」";
    }

    private void ResetResultForPendingCompare(string notice)
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _compareSpeed = null;
        _result = null;
        _lastLeftRoot = string.Empty;
        _lastRightRoot = string.Empty;
        _expanded.Clear();
        _vm.Rows = Array.Empty<DirRow>();
        _vm.FilteredCount = 0;
        _vm.FilteredFileCount = 0;
        _vm.DetailText = string.Empty;
        _vm.IsBusy = false;
        ResetCompareProgress();
        _vm.ShowEmptyNotice = true;
        _vm.EmptyNotice = notice;
        SetStatus("点击「对比分析」开始", StatusTone.Neutral);
    }

    private async Task CompareAsync()
    {
        string left = _vm.LeftPath.Trim();
        string right = _vm.RightPath.Trim();
        if (left.Length > 0 && Directory.Exists(left))
        {
            PathHistory.Add(_leftHistory, left);
        }

        if (right.Length > 0 && Directory.Exists(right))
        {
            PathHistory.Add(_rightHistory, right);
        }

        if (left.Length == 0 || right.Length == 0)
        {
            SetStatus("请先选择左右两个目录", StatusTone.Neutral);
            return;
        }

        if (!Directory.Exists(left))
        {
            SetStatus("左侧目录不存在：" + left, StatusTone.Error);
            ShowErrorNotice("左侧目录不存在");
            return;
        }

        if (!Directory.Exists(right))
        {
            SetStatus("右侧目录不存在：" + right, StatusTone.Error);
            ShowErrorNotice("右侧目录不存在");
            return;
        }

        string restoreKey = GetRestoreKey(left, right);
        if (!_restoredByPair.TryGetValue(restoreKey, out var restored))
        {
            restored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _restoredByPair[restoreKey] = restored;
        }

        _restoredDirectories = restored;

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
        _vm.FilteredCount = 0;
        _vm.FilteredFileCount = 0;
        _vm.IsBusy = true;
        ResetCompareProgress();
        _vm.ShowEmptyNotice = false;
        _vm.DetailText = string.Empty;
        SetStatus("正在扫描目录…", StatusTone.Neutral);

        try
        {
            var progress = new Progress<DirectoryCompareProgress>(p =>
            {
                if (!ReferenceEquals(_cts, cts))
                {
                    return;
                }

                if (p.Total > 0)
                {
                    int percent = Math.Clamp((int)Math.Round(p.Done * 100.0 / p.Total), 0, 100);
                    _vm.ProgressIsIndeterminate = false;
                    _vm.CompareProgress = percent;
                    _vm.DetailText = $"{p.Stage} {percent}% · {p.Done:N0} / {p.Total:N0}";
                }
                else
                {
                    _vm.ProgressIsIndeterminate = true;
                    _vm.DetailText = $"{p.Stage}已扫描 {p.Done:N0} 个文件夹";
                }

                if (!string.Equals(_vm.StatusText, p.Stage, StringComparison.Ordinal))
                {
                    SetStatus(p.Stage, StatusTone.Neutral);
                }
            });

            string leftRoot = left;
            string rightRoot = right;
            var filter = FileFilter.Parse(_vm.FilterText);
            var exclusions = new DirectoryExclusionPolicy(_exclusionRules, _restoredDirectories);
            var speedMode = _vm.IsFullSpeed ? CompareSpeedMode.Full : CompareSpeedMode.Auto;
            var speedControl = new CompareSpeedControl(speedMode);
            _compareSpeed = speedControl;
            var result = await Task.Run(
                () => DirectoryDiff.Compare(
                    leftRoot,
                    rightRoot,
                    filter,
                    progress,
                    cts.Token,
                    exclusions,
                    speedMode,
                    speedControl),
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
            SetStatus("对比失败：" + ex.Message, StatusTone.Error);
            ShowErrorNotice(ex.Message);
        }
        finally
        {
            if (ReferenceEquals(_cts, cts))
            {
                _vm.IsBusy = false;
                _compareSpeed = null;
            }
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(DirectoryViewModel.IsFullSpeed))
        {
            return;
        }

        _compareSpeed?.Mode = _vm.IsFullSpeed ? CompareSpeedMode.Full : CompareSpeedMode.Auto;
    }

    private void ApplyResult(DirectoryDiffResult result, string leftRoot, string rightRoot)
    {
        _result = result;
        _lastLeftRoot = leftRoot;
        _lastRightRoot = rightRoot;
        _vm.FilteredCount = result.Filtered.Count;
        _vm.FilteredFileCount = result.Stats.FilteredFileCount;

        var stats = result.Stats;
        _vm.LeftTitle = GetFolderTitle(leftRoot);
        _vm.RightTitle = GetFolderTitle(rightRoot);
        _vm.LeftMeta = $"{stats.LeftFileCount:N0} 个文件 · {DirectoryFormat.Size(stats.LeftBytes)}";
        _vm.RightMeta = $"{stats.RightFileCount:N0} 个文件 · {DirectoryFormat.Size(stats.RightBytes)}";

        RebuildRows();

        if (stats.LeftFileCount + stats.RightFileCount == 0
            && !FileFilter.Parse(_vm.FilterText).IncludesAll)
        {
            SetStatus("当前比对类型下没有文件", StatusTone.Warning);
        }
        else if (stats.ChangedFiles == 0 && stats.ScanErrors == 0)
        {
            SetStatus("两个目录内容一致", StatusTone.Success);
        }
        else if (stats.ChangedFiles == 0)
        {
            SetStatus($"{stats.ScanErrors:N0} 个目录无法读取，结果不完整", StatusTone.Warning);
        }
        else
        {
            SetStatus($"{stats.ChangedFiles:N0} 个文件存在差异", StatusTone.Warning);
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

        if (result.Filtered.Count > 0)
        {
            detail += $" · 已过滤 {result.Filtered.Count:N0} 个项目";
        }

        if (stats.FilteredFileCount > 0)
        {
            detail += $" · {stats.FilteredFileCount:N0} 个文件类型未匹配";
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

    private void SetStatus(string text, StatusTone tone)
    {
        _statusTone = tone;
        _vm.StatusText = text;
        _vm.StatusColor = ColorTheme.GetStatusBrush(tone);
    }

    private void ResetCompareProgress()
    {
        _vm.CompareProgress = 0;
        _vm.ProgressIsIndeterminate = true;
    }

    private void BrowseLeft_Click(object sender, RoutedEventArgs e)
    {
        string? path = PickFolder("选择左侧目录", _vm.LeftPath);
        if (path != null)
        {
            _vm.LeftPath = path;
            ResetResultForPendingCompare("已选择左侧目录，点击「对比分析」开始");
        }
    }

    private void BrowseRight_Click(object sender, RoutedEventArgs e)
    {
        string? path = PickFolder("选择右侧目录", _vm.RightPath);
        if (path != null)
        {
            _vm.RightPath = path;
            ResetResultForPendingCompare("已选择右侧目录，点击「对比分析」开始");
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

    private void FilteredItems_Click(object sender, RoutedEventArgs e)
    {
        if (_result == null)
        {
            return;
        }

        var window = new FilteredItemsWindow(
            _result.Filtered,
            _result.Stats.FilteredFileCount,
            _exclusionRules,
            _restoredDirectories.Count > 0)
        {
            Owner = this
        };
        window.ShowDialog();

        if (window.UpdatedRules != null)
        {
            ApplyExclusionRules(window.UpdatedRules);
            return;
        }

        if (window.ClearRestored)
        {
            _restoredDirectories.Clear();
            _restoredByPair.Remove(GetRestoreKey(_vm.LeftPath.Trim(), _vm.RightPath.Trim()));
            PersistRestoredDirectories();
            if (_result != null)
            {
                _ = CompareAsync();
            }

            return;
        }

        if (window.RestoredPaths.Count > 0)
        {
            foreach (string path in window.RestoredPaths)
            {
                _restoredDirectories.Add(path);
            }

            PersistRestoredDirectories();
            if (_result != null)
            {
                _ = CompareAsync();
            }
        }
    }

    private void ApplyExclusionRules(IReadOnlyList<DirectoryExclusionRule> rules)
    {
        _exclusionRules = rules.Select(rule => rule.Clone()).ToList();
        _settings.ExclusionRules = _exclusionRules.Select(rule => rule.Clone()).ToList();
        _settings.Save();

        if (_result != null)
        {
            _ = CompareAsync();
        }
    }

    private void Swap_Click(object sender, RoutedEventArgs e)
    {
        (_vm.LeftPath, _vm.RightPath) = (_vm.RightPath, _vm.LeftPath);
        ResetResultForPendingCompare("已交换左右两侧，点击「对比分析」开始");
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

    private void List_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _pressedRow = null;
        if (sender is not ListBox list)
        {
            return;
        }

        var container = ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) as ListBoxItem;
        if (container?.DataContext is DirRow row)
        {
            _pressedRow = row;
            _pressedPoint = e.GetPosition(list);
        }
    }

    private void List_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        DirRow? pressedRow = _pressedRow;
        _pressedRow = null;
        if (pressedRow == null || sender is not ListBox list)
        {
            return;
        }

        Point released = e.GetPosition(list);
        if (Math.Abs(released.X - _pressedPoint.X) > SystemParameters.MinimumHorizontalDragDistance
            || Math.Abs(released.Y - _pressedPoint.Y) > SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var container = ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) as ListBoxItem;
        if (container?.DataContext is not DirRow row || !ReferenceEquals(row, pressedRow))
        {
            return;
        }

        if (!row.IsDirectory)
        {
            return;
        }

        ActivateRow(row);
        e.Handled = true;
    }

    private void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBox list)
        {
            return;
        }

        var container = ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) as ListBoxItem;
        if (container?.DataContext is not DirRow row || row.IsDirectory)
        {
            return;
        }

        ActivateRow(row);
        e.Handled = true;
    }

    private void List_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBox list
            || ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) is not ListBoxItem container
            || container.DataContext is not DirRow row)
        {
            return;
        }

        string path = ReferenceEquals(list, LeftList) ? row.LeftFullPath : row.RightFullPath;
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        try
        {
            Point screen = PointToScreen(e.GetPosition(this));
            ShellContextMenu.Show(
                new System.Windows.Interop.WindowInteropHelper(this).Handle,
                path,
                (int)Math.Round(screen.X),
                (int)Math.Round(screen.Y));
            e.Handled = true;
        }
        catch (Exception ex)
        {
            SetStatus("无法打开系统右键菜单：" + ex.Message, StatusTone.Error);
            e.Handled = true;
        }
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

        SetStatus("该文件只存在于一侧，无法做内容对比", StatusTone.Neutral);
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

    private void LeftHistory_Click(object sender, RoutedEventArgs e)
    {
        ShowHistoryMenu(LeftHistoryButton, _leftHistory, isLeft: true);
    }

    private void RightHistory_Click(object sender, RoutedEventArgs e)
    {
        ShowHistoryMenu(RightHistoryButton, _rightHistory, isLeft: false);
    }

    private void ShowHistoryMenu(Button anchor, List<string> history, bool isLeft)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = anchor,
            Placement = PlacementMode.Bottom,
            MinWidth = 280
        };

        if (history.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = "暂无历史目录", IsEnabled = false });
        }
        else
        {
            foreach (string path in history)
            {
                var item = new MenuItem
                {
                    Header = new TextBlock
                    {
                        Text = path,
                        MaxWidth = 560,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    },
                    ToolTip = Directory.Exists(path) ? path : path + "\n（目录不存在）",
                    Padding = new Thickness(8, 5, 16, 5)
                };
                string target = path;
                item.Click += (_, _) =>
                {
                    if (isLeft)
                    {
                        _vm.LeftPath = target;
                    }
                    else
                    {
                        _vm.RightPath = target;
                    }

                    ResetResultForPendingCompare(isLeft
                        ? "已选择左侧目录，点击「对比分析」开始"
                        : "已选择右侧目录，点击「对比分析」开始");
                };
                menu.Items.Add(item);
            }
        }

        menu.Items.Add(new Separator());
        var clear = new MenuItem { Header = "清除历史" };
        clear.Click += (_, _) => history.Clear();
        menu.Items.Add(clear);

        menu.IsOpen = true;
    }

    private void CompareType_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingCompareType || CompareTypeBox.SelectedItem is not CompareTypeGroup group)
        {
            return;
        }

        if (group.IsCreateNew)
        {
            CreateCompareType(_vm.FilterText, _settings.SelectedCompareType, startEmpty: true);
            return;
        }

        ApplyCompareType(group);
    }

    private void EditCompareType_Click(object sender, RoutedEventArgs e)
    {
        if (CompareTypeBox.SelectedItem is CompareTypeGroup group
            && !group.IsCreateNew
            && !group.BuiltIn)
        {
            EditCompareType(group);
            return;
        }

        CreateCompareType(CompareTypeBox.SelectedItem is CompareTypeGroup selected
            && !selected.IsCreateNew
            ? selected.FilterText
            : _vm.FilterText,
            _settings.SelectedCompareType,
            startEmpty: false);
    }

    private void Colors_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ColorSettingsWindow(ColorTheme.CurrentColors)
        {
            Owner = this
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        ColorTheme.SetScheme(dialog.Scheme);
        ColorTheme.SaveTo(_settings);
        _settings.Save();
    }

    private void Theme_Changed(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton button || button.IsChecked != true)
        {
            return;
        }

        AppTheme theme = ReferenceEquals(button, DarkThemeButton) ? AppTheme.Dark : AppTheme.Light;
        if (ColorTheme.CurrentTheme != theme)
        {
            ColorTheme.SetTheme(theme);
            ColorTheme.Persist();
        }
    }

    private void OnThemeChanged()
    {
        SyncThemeButtons();
        _vm.StatusColor = ColorTheme.GetStatusBrush(_statusTone);
    }

    private void SyncThemeButtons()
    {
        LightThemeButton.IsChecked = ColorTheme.CurrentTheme == AppTheme.Light;
        DarkThemeButton.IsChecked = ColorTheme.CurrentTheme == AppTheme.Dark;
    }

    private void InitializeCompareTypes()
    {
        var groups = CompareTypeCatalog.CreateDisplayList(_customTypes);
        var selected = CompareTypeCatalog.FindByName(groups, _settings.SelectedCompareType)
            ?? CompareTypeCatalog.FindByFilterText(groups, _vm.FilterText);

        if (selected == null)
        {
            string normalized = CompareTypeCatalog.NormalizeFilterText(_vm.FilterText);
            string defaultCode = CompareTypeCatalog.NormalizeFilterText(FileFilter.DefaultText);
            if (normalized != "*" && normalized != defaultCode)
            {
                selected = new CompareTypeGroup
                {
                    Name = CompareTypeCatalog.CreateUniqueName(groups, "未命名类型"),
                    FilterText = normalized
                };
                _customTypes.Add(selected);
            }
        }

        if (selected != null)
        {
            _vm.FilterText = selected.FilterText;
        }

        RefreshCompareTypes(selected?.Name);
    }

    private void RefreshCompareTypes(string? preferredName)
    {
        var groups = CompareTypeCatalog.CreateDisplayList(_customTypes);
        _syncingCompareType = true;
        try
        {
            CompareTypeBox.ItemsSource = groups;
            var selected = CompareTypeCatalog.FindByName(groups, preferredName)
                ?? CompareTypeCatalog.FindByFilterText(groups, _vm.FilterText)
                ?? CompareTypeCatalog.Code;
            CompareTypeBox.SelectedItem = selected;
            _vm.FilterText = selected.FilterText;
            _settings.SelectedCompareType = selected.Name;
        }
        finally
        {
            _syncingCompareType = false;
        }

        UpdateCompareTypeSummary();
    }

    private void ApplyCompareType(CompareTypeGroup group)
    {
        _vm.FilterText = group.FilterText;
        _syncingCompareType = true;
        try
        {
            var groups = CompareTypeBox.ItemsSource as IEnumerable<CompareTypeGroup>;
            var actual = groups == null ? null : CompareTypeCatalog.FindByName(groups, group.Name);
            CompareTypeBox.SelectedItem = actual ?? group;
        }
        finally
        {
            _syncingCompareType = false;
        }

        _settings.SelectedCompareType = group.Name;
        UpdateCompareTypeSummary();
        if (_result != null)
        {
            _ = CompareAsync();
        }
    }

    private void CreateCompareType(string filterText, string? fallbackName, bool startEmpty)
    {
        var groups = CompareTypeCatalog.CreateDisplayList(_customTypes);
        string name = CompareTypeCatalog.CreateUniqueName(groups, "我的类型");
        var dialog = new CompareTypeEditorWindow(
            name,
            filterText,
            startEmpty,
            canDelete: false,
            groups.Select(group => group.Name))
        {
            Owner = this
        };
        if (dialog.ShowDialog() != true)
        {
            RefreshCompareTypes(fallbackName);
            return;
        }

        var created = new CompareTypeGroup
        {
            Name = dialog.TypeName,
            FilterText = dialog.FilterText
        };
        _customTypes.Add(created);
        RefreshCompareTypes(created.Name);
        PersistCompareTypes(created.Name);
        if (_result != null)
        {
            _ = CompareAsync();
        }
    }

    private void EditCompareType(CompareTypeGroup group)
    {
        var groups = CompareTypeCatalog.CreateDisplayList(_customTypes);
        var target = _customTypes.FirstOrDefault(
            candidate => string.Equals(candidate.Name, group.Name, StringComparison.OrdinalIgnoreCase))
            ?? group;
        var reserved = groups
            .Select(candidate => candidate.Name)
            .Where(candidate => !string.Equals(candidate, group.Name, StringComparison.OrdinalIgnoreCase));
        var dialog = new CompareTypeEditorWindow(
            group.Name,
            group.FilterText,
            startEmpty: false,
            canDelete: true,
            reserved)
        {
            Owner = this
        };

        if (dialog.ShowDialog() != true)
        {
            RefreshCompareTypes(group.Name);
            return;
        }

        if (dialog.DeleteRequested)
        {
            _customTypes.RemoveAll(
                candidate => string.Equals(candidate.Name, target.Name, StringComparison.OrdinalIgnoreCase));
            _vm.FilterText = CompareTypeCatalog.Code.FilterText;
            RefreshCompareTypes(CompareTypeCatalog.Code.Name);
            PersistCompareTypes(CompareTypeCatalog.Code.Name);
            if (_result != null)
            {
                _ = CompareAsync();
            }

            return;
        }

        target.Name = dialog.TypeName;
        target.FilterText = dialog.FilterText;
        RefreshCompareTypes(target.Name);
        PersistCompareTypes(target.Name);
        if (_result != null)
        {
            _ = CompareAsync();
        }
    }

    private void PersistCompareTypes(string? selectedName)
    {
        _settings.CustomCompareTypes = _customTypes.Select(group => group.Clone()).ToList();
        _settings.SelectedCompareType = selectedName;
        _settings.FilterText = _vm.FilterText;
        _settings.Save();
    }

    private void UpdateCompareTypeSummary()
    {
        var suffixes = FileFilter.ParseSuffixes(_vm.FilterText, out bool includesAll);
        if (includesAll)
        {
            CompareTypeSummary.Text = "比对全部文件";
            CompareTypeSummary.ToolTip = "已选择「全部文件」；版本库和构建缓存目录仍会跳过。";
            return;
        }

        string rules = FileFilter.FormatSuffixes(suffixes);
        CompareTypeSummary.Text = $"{suffixes.Count} 个后缀 · {rules}";
        CompareTypeSummary.ToolTip = rules;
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

    private void LeftPane_Drop(object sender, DragEventArgs e)
    {
        string? folder = ToFolder(GetFirstFile(e));
        if (folder == null)
        {
            return;
        }

        e.Handled = true;
        _vm.LeftPath = folder;
        ResetResultForPendingCompare("已选择左侧目录，点击「对比分析」开始");
    }

    private void RightPane_Drop(object sender, DragEventArgs e)
    {
        string? folder = ToFolder(GetFirstFile(e));
        if (folder == null)
        {
            return;
        }

        e.Handled = true;
        _vm.RightPath = folder;
        ResetResultForPendingCompare("已选择右侧目录，点击「对比分析」开始");
    }

    private void Window_Drop(object sender, DragEventArgs e)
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

        ResetResultForPendingCompare("已选择目录，点击「对比分析」开始");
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
        ColorTheme.ThemeChanged -= OnThemeChanged;

        _settings.LeftFolder = _vm.LeftPath;
        _settings.RightFolder = _vm.RightPath;
        _settings.LeftFolderHistory = [.. _leftHistory];
        _settings.RightFolderHistory = [.. _rightHistory];
        _settings.OnlyDifferences = _vm.OnlyDifferences;
        _settings.FullSpeed = _vm.IsFullSpeed;
        _settings.FilterText = _vm.FilterText;
        _settings.CustomCompareTypes = _customTypes.Select(group => group.Clone()).ToList();
        _settings.ExclusionRules = _exclusionRules.Select(rule => rule.Clone()).ToList();
        _settings.RestoredDirectories = _restoredByPair.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.ToList());
        ColorTheme.SaveTo(_settings);
        _settings.SelectedCompareType = CompareTypeBox.SelectedItem is CompareTypeGroup selected
            && !selected.IsCreateNew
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

    private void PersistRestoredDirectories()
    {
        _settings.RestoredDirectories = _restoredByPair.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.ToList());
        _settings.Save();
    }

    private static Dictionary<string, HashSet<string>> LoadRestoredDirectories(
        Dictionary<string, List<string>>? saved)
    {
        var result = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        if (saved == null)
        {
            return result;
        }

        foreach (var pair in saved)
        {
            result[pair.Key] = new HashSet<string>(
                pair.Value ?? [],
                StringComparer.OrdinalIgnoreCase);
        }

        return result;
    }

    private static string GetRestoreKey(string left, string right)
    {
        string first = NormalizeRestorePath(left);
        string second = NormalizeRestorePath(right);
        return string.Compare(first, second, StringComparison.OrdinalIgnoreCase) <= 0
            ? first + "|" + second
            : second + "|" + first;
    }

    private static string NormalizeRestorePath(string path)
    {
        try
        {
            return Path.GetFullPath(path).TrimEnd('\\', '/');
        }
        catch (Exception)
        {
            return path.Trim().TrimEnd('\\', '/');
        }
    }
}
