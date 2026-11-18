using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using SideCompare.Diff;
using SideCompare.ViewModels;

namespace SideCompare;

public partial class FileCompareWindow : Window
{
    private static readonly Brush SuccessBrush = CreateBrush(0x1F, 0x9D, 0x55);
    private static readonly Brush WarningBrush = CreateBrush(0xB4, 0x7A, 0x00);
    private static readonly Brush ErrorBrush = CreateBrush(0xD1, 0x3B, 0x44);
    private static readonly Brush NeutralBrush = CreateBrush(0x6B, 0x72, 0x80);

    private readonly MainViewModel _vm = new();
    private DiffResult? _diff;
    private int _currentHunk = -1;
    private CancellationTokenSource? _cts;
    private bool _syncingScroll;
    private bool _syncingSelection;
    private bool _resetPending;

    public FileCompareWindow()
        : this(null, null)
    {
    }

    public FileCompareWindow(string? leftPath, string? rightPath)
    {
        InitializeComponent();
        DataContext = _vm;

        if (!string.IsNullOrEmpty(leftPath))
        {
            _vm.LeftPath = leftPath;
        }

        if (!string.IsNullOrEmpty(rightPath))
        {
            _vm.RightPath = rightPath;
        }

        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_vm.LeftPath) && !string.IsNullOrWhiteSpace(_vm.RightPath))
        {
            await CompareAsync();
        }
        else
        {
            SetStatus("选择两个文件后开始对比", NeutralBrush);
        }
    }

    private async Task CompareAsync()
    {
        string left = _vm.LeftPath.Trim();
        string right = _vm.RightPath.Trim();
        if (left.Length == 0 || right.Length == 0)
        {
            SetStatus("请先选择左右两个文件", NeutralBrush);
            return;
        }

        _cts?.Cancel();
        _cts?.Dispose();
        var cts = new CancellationTokenSource();
        _cts = cts;

        _vm.IsBusy = true;
        _vm.HunkText = string.Empty;

        try
        {
            var options = new DiffOptions
            {
                IgnoreWhitespace = _vm.IgnoreWhitespace,
                IgnoreCase = _vm.IgnoreCase
            };

            var outcome = await Task.Run(() => CompareEngine.Run(left, right, options, cts.Token), cts.Token);
            if (cts.IsCancellationRequested)
            {
                return;
            }

            ApplyOutcome(outcome);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            SetStatus("对比失败：" + ex.Message, ErrorBrush);
        }
        finally
        {
            if (ReferenceEquals(_cts, cts))
            {
                _vm.IsBusy = false;
            }
        }
    }

    private void ApplyOutcome(CompareOutcome outcome)
    {
        _diff = outcome.Diff;
        _currentHunk = -1;
        _vm.Rows = outcome.Diff?.Rows ?? Array.Empty<DiffRow>();

        _vm.LeftTitle = outcome.Left.Path.Length > 0 ? outcome.Left.FileName : "未选择文件";
        _vm.RightTitle = outcome.Right.Path.Length > 0 ? outcome.Right.FileName : "未选择文件";
        _vm.LeftMeta = BuildMeta(outcome.Left);
        _vm.RightMeta = BuildMeta(outcome.Right);

        _vm.ShowLeftNotice = outcome.Left.Error != null;
        _vm.LeftNotice = outcome.Left.Error ?? string.Empty;
        _vm.ShowRightNotice = outcome.Right.Error != null;
        _vm.RightNotice = outcome.Right.Error ?? string.Empty;

        double width = Math.Max(EstimateWidth(outcome.Left), EstimateWidth(outcome.Right));
        _vm.ContentWidth = width;

        if (outcome.Error != null)
        {
            SetStatus("无法比较：" + outcome.Error, ErrorBrush);
            _vm.HunkText = string.Empty;
        }
        else if (outcome.Diff == null)
        {
            SetStatus("没有可显示的内容", NeutralBrush);
            _vm.HunkText = string.Empty;
        }
        else if (outcome.Diff.HunkCount == 0)
        {
            SetStatus(outcome.Note ?? "两个文件内容完全一致", SuccessBrush);
            _vm.HunkText = string.Empty;
        }
        else
        {
            string simplified = outcome.Diff.Simplified ? " · 差异极大，部分区域已简化显示" : string.Empty;
            SetStatus($"{outcome.Diff.HunkCount} 处差异 · {outcome.Diff.ChangedLineCount} 行不同{simplified}", WarningBrush);
            _vm.HunkText = $"0 / {outcome.Diff.HunkCount}";
        }

        LeftList.SelectedIndex = -1;
        RightList.SelectedIndex = -1;
        _resetPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(ResetScroll));
    }

    private void ResetScroll()
    {
        _resetPending = false;
        _syncingScroll = true;
        try
        {
            var left = FindScrollViewer(LeftList);
            var right = FindScrollViewer(RightList);
            left?.ScrollToVerticalOffset(0);
            left?.ScrollToHorizontalOffset(0);
            right?.ScrollToVerticalOffset(0);
            right?.ScrollToHorizontalOffset(0);
        }
        finally
        {
            _syncingScroll = false;
        }
    }

    private static string BuildMeta(FileContent file)
    {
        if (file.Error != null)
        {
            return file.SizeBytes > 0 ? file.SizeText : string.Empty;
        }

        return $"{file.EncodingName} · {file.NewlineName} · {file.Lines.Length:N0} 行 · {file.SizeText}";
    }

    private static double EstimateWidth(FileContent file)
    {
        if (file.Error != null)
        {
            return 420;
        }

        double width = (file.MaxLineLength + 3) * 7.9 + 90;
        return Math.Clamp(width, 420, 9000);
    }

    private void SetStatus(string text, Brush brush)
    {
        _vm.StatusText = text;
        _vm.StatusColor = brush;
    }

    private async void BrowseLeft_Click(object sender, RoutedEventArgs e)
    {
        string? path = PickFile("选择左侧文件", _vm.LeftPath);
        if (path != null)
        {
            _vm.LeftPath = path;
            await CompareAsync();
        }
    }

    private async void BrowseRight_Click(object sender, RoutedEventArgs e)
    {
        string? path = PickFile("选择右侧文件", _vm.RightPath);
        if (path != null)
        {
            _vm.RightPath = path;
            await CompareAsync();
        }
    }

    private string? PickFile(string title, string currentPath)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = "所有文件|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        if (!string.IsNullOrWhiteSpace(currentPath))
        {
            try
            {
                dialog.InitialDirectory = System.IO.Path.GetDirectoryName(currentPath);
                dialog.FileName = System.IO.Path.GetFileName(currentPath);
            }
            catch (ArgumentException)
            {
                // Keep default location.
            }
        }

        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private async void Compare_Click(object sender, RoutedEventArgs e)
    {
        await CompareAsync();
    }

    private async void Option_Changed(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_vm.LeftPath) && !string.IsNullOrWhiteSpace(_vm.RightPath))
        {
            await CompareAsync();
        }
    }

    private async void Swap_Click(object sender, RoutedEventArgs e)
    {
        (_vm.LeftPath, _vm.RightPath) = (_vm.RightPath, _vm.LeftPath);
        if (!string.IsNullOrWhiteSpace(_vm.LeftPath) && !string.IsNullOrWhiteSpace(_vm.RightPath))
        {
            await CompareAsync();
        }
    }

    private void PrevDiff_Click(object sender, RoutedEventArgs e)
    {
        StepDiff(-1);
    }

    private void NextDiff_Click(object sender, RoutedEventArgs e)
    {
        StepDiff(1);
    }

    private void StepDiff(int delta)
    {
        if (_diff == null || _diff.HunkStarts.Count == 0)
        {
            return;
        }

        int count = _diff.HunkStarts.Count;
        int next = _currentHunk < 0
            ? (delta > 0 ? 0 : count - 1)
            : _currentHunk + delta;
        next = Math.Clamp(next, 0, count - 1);

        _currentHunk = next;
        int row = _diff.HunkStarts[next];
        _vm.HunkText = $"{next + 1} / {count}";

        _syncingSelection = true;
        try
        {
            LeftList.SelectedIndex = row;
            RightList.SelectedIndex = row;
        }
        finally
        {
            _syncingSelection = false;
        }

        LeftList.ScrollIntoView(LeftList.Items[row]);
        RightList.ScrollIntoView(RightList.Items[row]);
        LeftList.Focus();

        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            var left = FindScrollViewer(LeftList);
            var right = FindScrollViewer(RightList);
            if (left != null && right != null)
            {
                _syncingScroll = true;
                try
                {
                    right.ScrollToVerticalOffset(left.VerticalOffset);
                }
                finally
                {
                    _syncingScroll = false;
                }
            }
        }));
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

            UpdateCurrentHunk(LeftList.SelectedIndex);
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

            UpdateCurrentHunk(RightList.SelectedIndex);
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    private void UpdateCurrentHunk(int row)
    {
        if (_diff == null || row < 0 || row >= _diff.Rows.Count)
        {
            return;
        }

        int hunk = _diff.Rows[row].HunkIndex;
        if (hunk >= 0)
        {
            _currentHunk = hunk;
            _vm.HunkText = $"{hunk + 1} / {_diff.HunkCount}";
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

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        ModifierKeys modifiers = Keyboard.Modifiers;

        if (e.Key == Key.F5)
        {
            e.Handled = true;
            _ = CompareAsync();
            return;
        }

        if (e.Key == Key.F7)
        {
            e.Handled = true;
            StepDiff((modifiers & ModifierKeys.Shift) != 0 ? -1 : 1);
            return;
        }

        if (modifiers == ModifierKeys.Alt && e.Key == Key.Down)
        {
            e.Handled = true;
            StepDiff(1);
            return;
        }

        if (modifiers == ModifierKeys.Alt && e.Key == Key.Up)
        {
            e.Handled = true;
            StepDiff(-1);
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
        string? path = GetFirstFile(e);
        if (path == null)
        {
            return;
        }

        e.Handled = true;
        _vm.LeftPath = path;
        await CompareAsync();
    }

    private async void RightPane_Drop(object sender, DragEventArgs e)
    {
        string? path = GetFirstFile(e);
        if (path == null)
        {
            return;
        }

        e.Handled = true;
        _vm.RightPath = path;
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
            _vm.LeftPath = files[0];
            _vm.RightPath = files[1];
        }
        else if (string.IsNullOrWhiteSpace(_vm.LeftPath))
        {
            _vm.LeftPath = files[0];
        }
        else
        {
            _vm.RightPath = files[0];
        }

        await CompareAsync();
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
    }

    private static Brush CreateBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
