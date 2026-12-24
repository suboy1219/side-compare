using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using SideCompare.Diff;
using SideCompare.Interop;
using SideCompare.Ui;
using SideCompare.ViewModels;

namespace SideCompare;

public partial class FileCompareWindow : Window
{
    private const double DiffRowHeight = 20;
    private const double CurrentHunkAnchorRatio = 0.34;

    private readonly MainViewModel _vm = new();
    private DiffResult? _diff;
    private HexDiffResult? _hexDiff;
    private FileContent? _leftFile;
    private FileContent? _rightFile;
    private int _currentHunk = -1;
    private int _pendingHunk = -1;
    private CancellationTokenSource? _cts;
    private bool _syncingScroll;
    private bool _syncingSelection;
    private bool _resetPending;
    private bool _forceClosing;
    private string _loadedLeftPath = string.Empty;
    private string _loadedRightPath = string.Empty;
    private StatusTone _statusTone = StatusTone.Neutral;

    public FileCompareWindow()
        : this(null, null)
    {
    }

    public FileCompareWindow(string? leftPath, string? rightPath)
    {
        InitializeComponent();
        LeftEditor.IsReadOnly = true;
        RightEditor.IsReadOnly = true;
        _rediffTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _rediffTimer.Tick += RediffTimer_Tick;
        LeftEditor.DocumentChanged += (_, _) => OnEditorDocumentChanged(true);
        RightEditor.DocumentChanged += (_, _) => OnEditorDocumentChanged(false);
        LeftEditor.ViewChanged += (_, _) => OnEditorViewChanged(true);
        RightEditor.ViewChanged += (_, _) => OnEditorViewChanged(false);
        LeftEditor.EditorGotFocus += (_, _) => _activeSideIsLeft = true;
        RightEditor.EditorGotFocus += (_, _) => _activeSideIsLeft = false;
        ColorTheme.AttachWindow(this);
        ColorTheme.ThemeChanged += OnThemeChanged;
        LeftList.ItemContainerGenerator.StatusChanged += ItemContainerGenerator_StatusChanged;
        RightList.ItemContainerGenerator.StatusChanged += ItemContainerGenerator_StatusChanged;
        SyncThemeButtons();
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
            SetStatus("选择两个文件后开始对比", StatusTone.Neutral);
        }
    }

    private int HunkCount => _hexDiff?.HunkCount ?? _diff?.HunkCount ?? 0;

    private int RowCount => _hexDiff?.Rows.Count ?? _diff?.Rows.Count ?? 0;

    private int HunkStartAt(int index)
    {
        return _hexDiff != null ? _hexDiff.HunkStarts[index] : _diff!.HunkStarts[index];
    }

    private int HunkIndexAt(int row)
    {
        return _hexDiff != null ? _hexDiff.Rows[row].HunkIndex : _diff!.Rows[row].HunkIndex;
    }

    private RowKind RowKindAt(int row)
    {
        return _hexDiff != null ? _hexDiff.Rows[row].Kind : _diff!.Rows[row].Kind;
    }

    private async Task CompareAsync(bool reloadFromDisk = true)
    {
        string left = _vm.LeftPath.Trim();
        string right = _vm.RightPath.Trim();
        if (left.Length == 0 || right.Length == 0)
        {
            SetStatus("请先选择左右两个文件", StatusTone.Neutral);
            return;
        }

        if (!reloadFromDisk)
        {
            await RecompareEditedTextAsync();
            return;
        }

        _rediffTimer.Stop();
        _cts?.Cancel();
        _cts?.Dispose();
        LeftEditor.IsReadOnly = true;
        RightEditor.IsReadOnly = true;
        var cts = new CancellationTokenSource();
        _cts = cts;

        _vm.IsBusy = true;
        _vm.HasDiff = false;
        _vm.HunkText = string.Empty;
        HunkActions.Visibility = Visibility.Collapsed;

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
            SetStatus("对比失败：" + ex.Message, StatusTone.Error);
            UpdateEditorReadOnlyState();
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
        _rediffTimer.Stop();
        HunkActions.Visibility = Visibility.Collapsed;
        _diff = outcome.Diff;
        _hexDiff = outcome.BinaryDiff;
        _leftFile = outcome.Left;
        _rightFile = outcome.Right;
        _loadedLeftPath = _vm.LeftPath.Trim();
        _loadedRightPath = _vm.RightPath.Trim();
        _currentHunk = -1;
        _pendingHunk = -1;
        _leftDirty = false;
        _rightDirty = false;
        _vm.IsHexMode = _hexDiff != null;
        UpdateEditorReadOnlyState();
        if (_hexDiff != null)
        {
            _suppressEditorEvents = true;
            try
            {
                LeftEditor.SetText(string.Empty);
                RightEditor.SetText(string.Empty);
            }
            finally
            {
                _suppressEditorEvents = false;
            }

            _leftSavedText = string.Empty;
            _rightSavedText = string.Empty;
            _leftLayout = null;
            _rightLayout = null;
            _leftToRightLine = Array.Empty<int>();
            _rightToLeftLine = Array.Empty<int>();
            _vm.Rows = _hexDiff.Rows;
            PrepareTextStateForCompare(_hexDiff.Rows);
            _vm.HasDiff = outcome.Error == null && HunkCount > 0;
        }
        else
        {
            _suppressEditorEvents = true;
            try
            {
                LeftEditor.SetText(outcome.Left.Error == null
                    ? TextFileLines.NormalizeEditorText(outcome.Left.Text)
                    : string.Empty);
                RightEditor.SetText(outcome.Right.Error == null
                    ? TextFileLines.NormalizeEditorText(outcome.Right.Text)
                    : string.Empty);
            }
            finally
            {
                _suppressEditorEvents = false;
            }

            _leftSavedText = LeftEditor.Text;
            _rightSavedText = RightEditor.Text;
            PrepareTextStateForCompare(Array.Empty<object>());
            if (_diff != null)
            {
                ApplyTextDiffPresentation(_diff, resetNavigation: true);
            }
            else
            {
                _leftLayout = null;
                _rightLayout = null;
                _vm.Rows = Array.Empty<object>();
                _vm.HasDiff = false;
                BuildDiffMarkers();
            }
        }

        _vm.LeftMeta = BuildMeta(outcome.Left, _hexDiff, isLeft: true);
        _vm.RightMeta = BuildMeta(outcome.Right, _hexDiff, isLeft: false);
        UpdateDirtyPresentation();

        _vm.ShowLeftNotice = outcome.Left.Error != null;
        _vm.LeftNotice = outcome.Left.Error ?? string.Empty;
        _vm.ShowRightNotice = outcome.Right.Error != null;
        _vm.RightNotice = outcome.Right.Error ?? string.Empty;

        double width = _hexDiff != null
            ? 760
            : Math.Max(EstimateWidth(outcome.Left), EstimateWidth(outcome.Right));
        _vm.ContentWidth = width;

        if (outcome.Error != null)
        {
            SetStatus("无法比较：" + outcome.Error, StatusTone.Error);
            _vm.HunkText = string.Empty;
        }
        else if (_hexDiff != null)
        {
            ApplyHexStatus(_hexDiff);
        }
        else if (outcome.Diff == null)
        {
            SetStatus("没有可显示的内容", StatusTone.Neutral);
            _vm.HunkText = string.Empty;
        }
        else if (outcome.Diff.HunkCount == 0)
        {
            SetStatus(outcome.Note ?? "两个文件内容完全一致", StatusTone.Success);
            _vm.HunkText = string.Empty;
        }
        else
        {
            string simplified = outcome.Diff.Simplified ? " · 差异极大，部分区域已简化显示" : string.Empty;
            SetStatus($"{outcome.Diff.HunkCount} 处差异 · {outcome.Diff.ChangedLineCount} 行不同{simplified}", StatusTone.Warning);
            _vm.HunkText = $"0 / {outcome.Diff.HunkCount}";
        }

        LeftList.SelectedIndex = -1;
        RightList.SelectedIndex = -1;
        _editVersion++;
        _resetPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(ResetScroll));
    }

    private void ApplyHexStatus(HexDiffResult hex)
    {
        if (hex.DifferentByteCount == 0)
        {
            string unchangedPreview = hex.Truncated
                ? $" · Hex 预览 {FormatOffset(hex.PreviewStart)}–{FormatOffset(Math.Max(hex.LeftPreviewEnd, hex.RightPreviewEnd))}"
                : string.Empty;
            SetStatus($"两个文件内容完全一致{unchangedPreview}", StatusTone.Success);
            _vm.HunkText = string.Empty;
            return;
        }

        if (hex.HunkCount == 0)
        {
            SetStatus("文件内容不同，但差异不在预览范围内", StatusTone.Warning);
            _vm.HunkText = string.Empty;
            return;
        }

        string simplified = hex.Simplified ? " · 差异极大，部分区域已简化显示" : string.Empty;
        string preview = hex.Truncated
            ? $" · Hex 预览 {FormatOffset(hex.PreviewStart)}–{FormatOffset(Math.Max(hex.LeftPreviewEnd, hex.RightPreviewEnd))}"
            : string.Empty;
        SetStatus(
            $"{hex.HunkCount} 处差异 · {hex.DifferentByteCount:N0} 个字节不同{simplified}{preview}",
            StatusTone.Warning);
        _vm.HunkText = $"0 / {hex.HunkCount}";
    }

    private void UpdateEditorReadOnlyState()
    {
        LeftEditor.IsReadOnly = _vm.IsHexMode
            || _leftFile == null
            || _leftFile.Error != null
            || _leftFile.Path.Length == 0;
        RightEditor.IsReadOnly = _vm.IsHexMode
            || _rightFile == null
            || _rightFile.Error != null
            || _rightFile.Path.Length == 0;
    }

    private static string FormatOffset(long value) => value.ToString("X8");

    private void ResetScroll()
    {
        _resetPending = false;

        if (!_vm.IsHexMode)
        {
            if (HunkCount > 0)
            {
                int target = _pendingHunk >= 0
                    ? Math.Min(_pendingHunk, HunkCount - 1)
                    : 0;
                _pendingHunk = -1;
                GoToHunk(target, focusList: false);
                SchedulePostResetRefresh();
                return;
            }

            _pendingHunk = -1;
            HunkActions.Visibility = Visibility.Collapsed;
            _syncingEditorScroll = true;
            LeftEditor.ScrollToTop();
            RightEditor.ScrollToTop();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => _syncingEditorScroll = false));
            BuildDiffMarkers();
            PositionHunkActions();
            SchedulePostResetRefresh();
            return;
        }

        if (HunkCount > 0)
        {
            int target = _pendingHunk >= 0
                ? Math.Min(_pendingHunk, HunkCount - 1)
                : 0;
            _pendingHunk = -1;
            GoToHunk(target, focusList: false);
            SchedulePostResetRefresh();
            return;
        }

        _pendingHunk = -1;
        HunkActions.Visibility = Visibility.Collapsed;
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

        BuildDiffMarkers();
        PositionHunkActions();
        SchedulePostResetRefresh();
    }

    private void DiffOverview_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        BuildDiffMarkers();
    }

    private void HunkActionLayer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        PositionHunkActions();
    }

    private void PositionHunkActions()
    {
        if (_currentHunk < 0 || _currentHunk >= HunkCount || _vm.IsBusy)
        {
            HunkActions.Visibility = Visibility.Collapsed;
            return;
        }

        if (!_vm.IsHexMode)
        {
            PositionEditorHunkActions();
            return;
        }

        int row = HunkStartAt(_currentHunk);
        var scroll = FindScrollViewer(LeftList);
        if (scroll == null
            || row < 0
            || row >= LeftList.Items.Count
            || LeftList.ItemContainerGenerator.ContainerFromIndex(row) is not ListBoxItem container)
        {
            HunkActions.Visibility = Visibility.Collapsed;
            return;
        }

        try
        {
            Point inList = container.TransformToAncestor(scroll).Transform(new Point(0, 0));
            if (inList.Y + container.ActualHeight <= 0 || inList.Y >= scroll.ViewportHeight)
            {
                HunkActions.Visibility = Visibility.Collapsed;
                return;
            }

            Point containerInWindow = container.TransformToAncestor(this).Transform(new Point(0, 0));
            Point scrollInWindow = scroll.TransformToAncestor(this).Transform(new Point(0, 0));
            Point layerInWindow = HunkActionLayer.TransformToAncestor(this).Transform(new Point(0, 0));

            HunkActions.Visibility = Visibility.Visible;
            HunkActions.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double height = HunkActions.DesiredSize.Height;
            double viewportTop = scrollInWindow.Y - layerInWindow.Y;
            double top = containerInWindow.Y - layerInWindow.Y + (container.ActualHeight - height) / 2;
            double minTop = viewportTop;
            double maxTop = viewportTop + scroll.ViewportHeight - height;
            if (maxTop < minTop)
            {
                HunkActions.Visibility = Visibility.Collapsed;
                return;
            }

            Canvas.SetTop(HunkActions, Math.Clamp(top, minTop, maxTop));
            Canvas.SetLeft(HunkActions, Math.Max(0, (HunkActionLayer.ActualWidth - HunkActions.Width) / 2));
        }
        catch (InvalidOperationException)
        {
            HunkActions.Visibility = Visibility.Collapsed;
        }
    }

    private void PositionEditorHunkActions()
    {
        bool sideLeft = _activeSideIsLeft;
        DiffSideLayout? layout = sideLeft ? _leftLayout : _rightLayout;
        if (layout == null || _currentHunk < 0 || _currentHunk >= layout.HunkRanges.Length)
        {
            HunkActions.Visibility = Visibility.Collapsed;
            return;
        }

        DiffHunkLineRange range = layout.HunkRanges[_currentHunk];
        if (!range.HasLine)
        {
            sideLeft = !sideLeft;
            layout = sideLeft ? _leftLayout : _rightLayout;
            if (layout == null || _currentHunk >= layout.HunkRanges.Length)
            {
                HunkActions.Visibility = Visibility.Collapsed;
                return;
            }

            range = layout.HunkRanges[_currentHunk];
        }

        DiffEditor editor = GetEditor(sideLeft);
        int line = ClampRangeStart(range, editor);
        if (!editor.TryGetLineViewportTop(line, out double lineTop))
        {
            HunkActions.Visibility = Visibility.Collapsed;
            return;
        }

        try
        {
            Point editorInWindow = editor.TranslatePoint(new Point(0, 0), this);
            Point layerInWindow = HunkActionLayer.TranslatePoint(new Point(0, 0), this);
            HunkActions.Visibility = Visibility.Visible;
            HunkActions.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double height = HunkActions.DesiredSize.Height;
            double viewportTop = editorInWindow.Y - layerInWindow.Y;
            double top = editorInWindow.Y + lineTop - layerInWindow.Y + (editor.LineHeight - height) / 2;
            double minTop = viewportTop;
            double maxTop = viewportTop + editor.ScrollViewportHeight - height;
            if (maxTop < minTop)
            {
                HunkActions.Visibility = Visibility.Collapsed;
                return;
            }

            Canvas.SetTop(HunkActions, Math.Clamp(top, minTop, maxTop));
            Canvas.SetLeft(HunkActions, Math.Max(0, (HunkActionLayer.ActualWidth - HunkActions.Width) / 2));
        }
        catch (InvalidOperationException)
        {
            HunkActions.Visibility = Visibility.Collapsed;
        }
    }

    private void BuildDiffMarkers()
    {
        LeftDiffOverview.Children.Clear();
        RightDiffOverview.Children.Clear();
        if (HunkCount == 0)
        {
            return;
        }

        if (!_vm.IsHexMode)
        {
            BuildEditorDiffMarkers();
            return;
        }

        var scroll = FindScrollViewer(LeftList);
        double height = LeftDiffOverview.ActualHeight;
        if (scroll == null || scroll.ExtentHeight <= 0 || height <= 0)
        {
            return;
        }

        if (scroll.ComputedVerticalScrollBarVisibility != Visibility.Visible)
        {
            return;
        }

        const double inset = 17;
        double trackHeight = height - inset * 2;
        if (trackHeight <= 0)
        {
            return;
        }

        double scale = trackHeight / scroll.ExtentHeight;
        int count = HunkCount;
        for (int i = 0; i < count; i++)
        {
            int start = HunkStartAt(i);
            int end = start + 1;
            while (end < RowCount && HunkIndexAt(end) == i)
            {
                end++;
            }

            if (end <= start)
            {
                continue;
            }

            double top = inset + start * DiffRowHeight * scale;
            double markerHeight = Math.Max(3, (end - start) * DiffRowHeight * scale);
            markerHeight = Math.Min(markerHeight, height - inset - top);
            if (markerHeight <= 0)
            {
                continue;
            }

            Brush brush = MarkerBrushFor(DescribeHunk(start, end));
            AddMarker(LeftDiffOverview, top, markerHeight, brush);
            AddMarker(RightDiffOverview, top, markerHeight, brush);
        }
    }

    private void BuildEditorDiffMarkers()
    {
        const double inset = 17;
        for (int side = 0; side < 2; side++)
        {
            bool left = side == 0;
            Canvas canvas = left ? LeftDiffOverview : RightDiffOverview;
            DiffEditor editor = GetEditor(left);
            DiffSideLayout? layout = left ? _leftLayout : _rightLayout;
            double height = canvas.ActualHeight;
            double trackHeight = height - inset * 2;
            if (layout == null
                || trackHeight <= 0
                || editor.ScrollExtentHeight <= editor.ScrollViewportHeight + 0.5)
            {
                continue;
            }

            double lineHeight = editor.LineHeight;
            double extent = Math.Max(editor.ScrollExtentHeight, editor.DisplayLineCount * lineHeight);
            if (extent <= 0)
            {
                continue;
            }

            double scale = trackHeight / extent;
            int count = Math.Min(HunkCount, layout.HunkRanges.Length);
            for (int i = 0; i < count; i++)
            {
                int start = HunkStartAt(i);
                int end = start + 1;
                while (end < RowCount && HunkIndexAt(end) == i)
                {
                    end++;
                }

                if (end <= start)
                {
                    continue;
                }

                DiffHunkLineRange range = layout.HunkRanges[i];
                int startLine = Math.Clamp(range.Start, 0, layout.LineCount);
                double top = inset + startLine * lineHeight * scale;
                double markerHeight = range.HasLine
                    ? Math.Max(3, Math.Max(1, range.End - range.Start) * lineHeight * scale)
                    : 3;
                markerHeight = Math.Min(markerHeight, height - inset - top);
                if (top >= height - inset || markerHeight <= 0)
                {
                    continue;
                }

                AddMarker(canvas, top, markerHeight, MarkerBrushFor(DescribeHunk(start, end)));
            }
        }
    }

    private RowKind DescribeHunk(int start, int end)
    {
        bool hasLeftOnly = false;
        bool hasRightOnly = false;
        for (int i = start; i < end; i++)
        {
            switch (RowKindAt(i))
            {
                case RowKind.Changed:
                    return RowKind.Changed;
                case RowKind.LeftOnly:
                    hasLeftOnly = true;
                    break;
                case RowKind.RightOnly:
                    hasRightOnly = true;
                    break;
            }
        }

        if (hasLeftOnly && hasRightOnly)
        {
            return RowKind.Changed;
        }

        return hasLeftOnly ? RowKind.LeftOnly : RowKind.RightOnly;
    }

    private static Brush MarkerBrushFor(RowKind kind)
    {
        string key = kind switch
        {
            RowKind.Changed => "ChangedAccentBrush",
            RowKind.LeftOnly => "RemovedAccentBrush",
            _ => "AddedAccentBrush"
        };

        return ColorTheme.GetBrush(key);
    }

    private static void AddMarker(Canvas canvas, double top, double height, Brush brush)
    {
        var marker = new Rectangle
        {
            Width = canvas.Width,
            Height = height,
            Fill = brush,
            RadiusX = 1.5,
            RadiusY = 1.5
        };
        Canvas.SetTop(marker, top);
        Canvas.SetLeft(marker, 0);
        canvas.Children.Add(marker);
    }

    private static string BuildMeta(FileContent file, HexDiffResult? hex, bool isLeft)
    {
        if (file.Error != null)
        {
            return file.SizeBytes > 0 ? file.SizeText : string.Empty;
        }

        if (hex != null)
        {
            string kind = file.IsBinary ? "二进制" : $"{file.EncodingName}（按字节）";
            string preview = hex.IsTruncatedFor(isLeft, file.SizeBytes) ? " · 预览" : string.Empty;
            return $"{kind} · {file.SizeText}{preview}";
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

    private void SetStatus(string text, StatusTone tone)
    {
        _statusTone = tone;
        _vm.StatusText = text;
        _vm.StatusColor = ColorTheme.GetStatusBrush(tone);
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
        LeftEditor.RefreshTheme();
        RightEditor.RefreshTheme();
        BuildDiffMarkers();
        HighlightTextBlock.InvalidateAppearance();
        RefreshVisibleHighlights(true, force: true);
        RefreshVisibleHighlights(false, force: true);
    }

    private void SyncThemeButtons()
    {
        LightThemeButton.IsChecked = ColorTheme.CurrentTheme == AppTheme.Light;
        DarkThemeButton.IsChecked = ColorTheme.CurrentTheme == AppTheme.Dark;
    }

    private async void BrowseLeft_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmLeaveFiles())
        {
            return;
        }

        string? path = PickFile("选择左侧文件", _vm.LeftPath);
        if (path != null)
        {
            _vm.LeftPath = path;
            await CompareAsync(reloadFromDisk: true);
        }
    }

    private async void BrowseRight_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmLeaveFiles())
        {
            return;
        }

        string? path = PickFile("选择右侧文件", _vm.RightPath);
        if (path != null)
        {
            _vm.RightPath = path;
            await CompareAsync(reloadFromDisk: true);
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
        await RequestCompareAsync();
    }

    private async Task RequestCompareAsync()
    {
        string left = _vm.LeftPath.Trim();
        string right = _vm.RightPath.Trim();
        if (left.Length == 0 || right.Length == 0)
        {
            SetStatus("请先选择左右两个文件", StatusTone.Neutral);
            return;
        }

        bool sameLoadedPaths = string.Equals(left, _loadedLeftPath, StringComparison.OrdinalIgnoreCase)
            && string.Equals(right, _loadedRightPath, StringComparison.OrdinalIgnoreCase);
        if (!sameLoadedPaths)
        {
            if (!ConfirmLeaveFiles())
            {
                return;
            }

            await CompareAsync(reloadFromDisk: true);
            return;
        }

        if (_leftDirty || _rightDirty)
        {
            await CompareAsync(reloadFromDisk: false);
        }
        else
        {
            await CompareAsync(reloadFromDisk: true);
        }
    }

    private async void Option_Changed(object sender, RoutedEventArgs e)
    {
        if (!_vm.IsBusy && CanRecompareEditedText())
        {
            await RecompareEditedTextAsync();
        }
    }

    private async void Swap_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmLeaveFiles())
        {
            return;
        }

        (_vm.LeftPath, _vm.RightPath) = (_vm.RightPath, _vm.LeftPath);
        if (!string.IsNullOrWhiteSpace(_vm.LeftPath) && !string.IsNullOrWhiteSpace(_vm.RightPath))
        {
            await CompareAsync(reloadFromDisk: true);
        }
    }

    private async void CopyToLeft_Click(object sender, RoutedEventArgs e)
    {
        await CopyHunkAsync(toRight: false);
    }

    private async void CopyToRight_Click(object sender, RoutedEventArgs e)
    {
        await CopyHunkAsync(toRight: true);
    }

    private async Task CopyHunkAsync(bool toRight)
    {
        if (_vm.IsBusy)
        {
            return;
        }

        if (_vm.IsHexMode)
        {
            SetStatus("十六进制视图为只读，不支持复制差异", StatusTone.Neutral);
            return;
        }

        if (_diff == null || _currentHunk < 0 || _currentHunk >= _diff.HunkStarts.Count)
        {
            SetStatus("请先定位到一处差异再复制", StatusTone.Neutral);
            return;
        }

        FileContent? targetFile = toRight ? _rightFile : _leftFile;
        if (targetFile == null || targetFile.Error != null || targetFile.Path.Length == 0)
        {
            SetStatus("目标文件内容未加载，无法复制", StatusTone.Error);
            return;
        }

        DiffEditor targetEditor = GetEditor(!toRight);
        int hunk = _currentHunk;
        HunkPatch patch;
        try
        {
            patch = FilePatch.Build(_diff, hunk, toRight, targetEditor.GetFileLines());
        }
        catch (Exception ex)
        {
            SetStatus("无法复制：" + ex.Message, StatusTone.Error);
            return;
        }

        string targetLabel = toRight ? "右" : "左";
        string newText = TextFileLines.Join(
            patch.NewTargetLines,
            targetFile.NewlineSequence,
            targetEditor.EndsWithNewline);
        if (TextFileLines.NormalizedEquals(newText, targetEditor.Text))
        {
            SetStatus("目标侧已与当前差异一致", StatusTone.Neutral);
            return;
        }

        try
        {
            _suppressEditorEvents = true;
            try
            {
                _rediffTimer.Stop();
                targetEditor.ReplaceAllTextUndoable(newText, targetEditor.VerticalScrollOffset);
            }
            finally
            {
                _suppressEditorEvents = false;
            }
        }
        catch (Exception ex)
        {
            SetStatus("无法复制：" + ex.Message, StatusTone.Error);
            return;
        }

        _editVersion++;
        _activeSideIsLeft = !toRight;
        UpdateDirtyState(!toRight);
        targetEditor.FocusInput();
        _pendingHunk = hunk;
        SetStatus($"已复制当前差异到{targetLabel}侧编辑区 · 正在重新比较…", StatusTone.Neutral);
        await RecompareEditedTextAsync();
        if (_diff != null && _diff.HunkCount > 0)
        {
            int targetHunk = Math.Min(hunk, _diff.HunkCount - 1);
            _pendingHunk = -1;
            GoToHunk(targetHunk, focusList: false);
            SetStatus(
                $"已复制当前差异到{targetLabel}侧编辑区 · 未保存 · 剩余 {_diff.HunkCount} 处差异",
                StatusTone.Success);
        }
        else
        {
            _pendingHunk = -1;
            _currentHunk = -1;
            _vm.HunkText = string.Empty;
            HunkActions.Visibility = Visibility.Collapsed;
            SetStatus($"已复制当前差异到{targetLabel}侧编辑区 · 未保存 · 两个文件内容一致", StatusTone.Success);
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
        if (HunkCount == 0)
        {
            return;
        }

        int count = HunkCount;
        int next = _currentHunk < 0
            ? (delta > 0 ? 0 : count - 1)
            : _currentHunk + delta;
        next = ((next % count) + count) % count;

        GoToHunk(next, focusList: true);
    }

    private void GoToHunk(int index, bool focusList)
    {
        if (index < 0 || index >= HunkCount)
        {
            return;
        }

        if (!_vm.IsHexMode)
        {
            GoToTextHunk(index, focusList);
            return;
        }

        _currentHunk = index;
        int row = HunkStartAt(index);
        _vm.HunkText = $"{index + 1} / {HunkCount}";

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

        ScrollRowIntoView(row);

        if (focusList)
        {
            (_activeSideIsLeft ? LeftList : RightList).Focus();
        }
    }

    private void GoToTextHunk(int index, bool focusList)
    {
        _currentHunk = index;
        _vm.HunkText = $"{index + 1} / {HunkCount}";
        if (_leftLayout == null || _rightLayout == null)
        {
            return;
        }

        int leftLine = ClampRangeStart(_leftLayout.HunkRanges[index], LeftEditor);
        int rightLine = ClampRangeStart(_rightLayout.HunkRanges[index], RightEditor);
        bool activeLeft = _activeSideIsLeft;
        DiffEditor active = GetEditor(activeLeft);
        active.SetCaretToLine(activeLeft ? leftLine : rightLine);
        _syncingEditorScroll = true;
        LeftEditor.ScrollToLine(leftLine, CurrentHunkAnchorRatio);
        RightEditor.ScrollToLine(rightLine, CurrentHunkAnchorRatio);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            _syncingEditorScroll = false;
            BuildDiffMarkers();
            PositionHunkActions();
        }));

        if (focusList)
        {
            active.FocusInput();
        }

        PositionHunkActions();
    }

    private void ScrollRowIntoView(int row)
    {
        if (row < LeftList.Items.Count)
        {
            LeftList.ScrollIntoView(LeftList.Items[row]);
        }

        if (row < RightList.Items.Count)
        {
            RightList.ScrollIntoView(RightList.Items[row]);
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => CenterRow(row)));
    }

    private void CenterRow(int row)
    {
        var left = FindScrollViewer(LeftList);
        var right = FindScrollViewer(RightList);
        if (left == null || right == null)
        {
            return;
        }

        double offset = left.VerticalOffset;
        if (LeftList.ItemContainerGenerator.ContainerFromIndex(row) is not ListBoxItem)
        {
            LeftList.UpdateLayout();
        }

        if (LeftList.ItemContainerGenerator.ContainerFromIndex(row) is ListBoxItem container)
        {
            try
            {
                Point position = container.TransformToAncestor(left).Transform(new Point(0, 0));
                double target = left.VerticalOffset + position.Y - left.ViewportHeight * CurrentHunkAnchorRatio;
                offset = Math.Clamp(target, 0, left.ScrollableHeight);
            }
            catch (InvalidOperationException)
            {
                // Keep the offset produced by ScrollIntoView.
            }
        }

        _syncingScroll = true;
        try
        {
            left.ScrollToVerticalOffset(offset);
            right.ScrollToVerticalOffset(offset);
        }
        finally
        {
            _syncingScroll = false;
        }

        BuildDiffMarkers();
        PositionHunkActions();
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
        if (row < 0 || row >= RowCount)
        {
            return;
        }

        int hunk = HunkIndexAt(row);
        if (hunk >= 0)
        {
            _currentHunk = hunk;
            _vm.HunkText = $"{hunk + 1} / {HunkCount}";
            PositionHunkActions();
        }
    }

    private void UpdateCurrentHunkFromScroll(ScrollViewer scroll)
    {
        if (HunkCount == 0 || RowCount == 0 || scroll.ViewportHeight <= 0)
        {
            return;
        }

        int firstRow = Math.Clamp((int)Math.Floor(scroll.VerticalOffset / DiffRowHeight), 0, RowCount - 1);
        int lastRow = Math.Clamp(
            (int)Math.Floor((scroll.VerticalOffset + scroll.ViewportHeight - 1) / DiffRowHeight),
            0,
            RowCount - 1);
        double anchor = (scroll.VerticalOffset + scroll.ViewportHeight * CurrentHunkAnchorRatio) / DiffRowHeight;
        int anchorRow = Math.Clamp((int)Math.Floor(anchor), 0, RowCount - 1);

        int hunk = HunkIndexAt(anchorRow);
        if (hunk < 0)
        {
            int upHunk = -1;
            double upDistance = double.MaxValue;
            for (int row = anchorRow - 1; row >= firstRow; row--)
            {
                int candidate = HunkIndexAt(row);
                if (candidate >= 0)
                {
                    upHunk = candidate;
                    upDistance = anchor - row;
                    break;
                }
            }

            int downHunk = -1;
            double downDistance = double.MaxValue;
            for (int row = anchorRow + 1; row <= lastRow; row++)
            {
                int candidate = HunkIndexAt(row);
                if (candidate >= 0)
                {
                    downHunk = candidate;
                    downDistance = row - anchor;
                    break;
                }
            }

            if (upHunk >= 0 && upDistance <= downDistance)
            {
                hunk = upHunk;
            }
            else if (downHunk >= 0)
            {
                hunk = downHunk;
            }
        }

        if (hunk < 0 || hunk == _currentHunk)
        {
            return;
        }

        _currentHunk = hunk;
        _vm.HunkText = $"{hunk + 1} / {HunkCount}";
        int startRow = HunkStartAt(hunk);
        _syncingSelection = true;
        try
        {
            LeftList.SelectedIndex = startRow;
            RightList.SelectedIndex = startRow;
        }
        finally
        {
            _syncingSelection = false;
        }

        PositionHunkActions();
    }

    private void List_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (!_vm.IsHexMode)
        {
            return;
        }

        if (sender is not ListBox source)
        {
            return;
        }

        if (HasActiveTextHighlights)
        {
            RefreshVisibleHighlights(ReferenceEquals(source, LeftList));
            QueueVisibleHighlightRefresh();
        }

        if (ReferenceEquals(source, LeftList))
        {
            PositionHunkActions();
        }

        if (_syncingScroll || _resetPending)
        {
            return;
        }

        if (e.VerticalChange == 0 && e.ExtentHeightChange == 0)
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

        if (Math.Abs(sourceScroll.VerticalOffset - targetScroll.VerticalOffset) >= 0.5)
        {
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

        UpdateCurrentHunkFromScroll(sourceScroll);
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
            _ = RequestCompareAsync();
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (CloseOpenSearchFromWindow())
            {
                return;
            }

            Close();
            return;
        }

        if (HandleTextShortcut(e))
        {
            return;
        }

        ModifierKeys modifiers = Keyboard.Modifiers;

        if (e.Key == Key.F5)
        {
            e.Handled = true;
            _ = RequestCompareAsync();
            return;
        }

        if (e.Key == Key.F7)
        {
            e.Handled = true;
            StepDiff((modifiers & ModifierKeys.Shift) != 0 ? -1 : 1);
            return;
        }

        if (modifiers == ModifierKeys.Alt && e.Key == Key.Left)
        {
            e.Handled = true;
            _ = CopyHunkAsync(toRight: false);
            return;
        }

        if (modifiers == ModifierKeys.Alt && e.Key == Key.Right)
        {
            e.Handled = true;
            _ = CopyHunkAsync(toRight: true);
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

        if (modifiers == ModifierKeys.Control && e.Key == Key.S)
        {
            e.Handled = true;
            _ = SaveActiveSideAsync();
            return;
        }

        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.S)
        {
            e.Handled = true;
            Swap_Click(sender, e);
        }
    }

    private void LeftPane_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (KeepNativeContextMenu(e.OriginalSource))
        {
            return;
        }

        if (TryShowTextContextMenu(LeftList, true, e))
        {
            e.Handled = true;
            return;
        }

        ShowShellContextMenu(_vm.LeftPath, e);
    }

    private void RightPane_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (KeepNativeContextMenu(e.OriginalSource))
        {
            return;
        }

        if (TryShowTextContextMenu(RightList, false, e))
        {
            e.Handled = true;
            return;
        }

        ShowShellContextMenu(_vm.RightPath, e);
    }

    private void ShowShellContextMenu(string? path, MouseButtonEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        string fullPath = path.Trim();
        if (!File.Exists(fullPath) && !Directory.Exists(fullPath))
        {
            return;
        }

        try
        {
            Point screen = PointToScreen(e.GetPosition(this));
            ShellContextMenu.Show(
                new System.Windows.Interop.WindowInteropHelper(this).Handle,
                fullPath,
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

    private static bool KeepNativeContextMenu(object? source)
    {
        var current = source as DependencyObject;
        while (current != null)
        {
            if (current is TextBoxBase or ButtonBase or ScrollBar or Slider or DiffEditor)
            {
                return true;
            }

            if (current is ListBox)
            {
                return false;
            }

            current = current is Visual or Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return false;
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
        if (!ConfirmLeaveFiles())
        {
            return;
        }

        _vm.LeftPath = path;
        await CompareAsync(reloadFromDisk: true);
    }

    private async void RightPane_Drop(object sender, DragEventArgs e)
    {
        string? path = GetFirstFile(e);
        if (path == null)
        {
            return;
        }

        e.Handled = true;
        if (!ConfirmLeaveFiles())
        {
            return;
        }

        _vm.RightPath = path;
        await CompareAsync(reloadFromDisk: true);
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0)
        {
            return;
        }

        e.Handled = true;
        if (!ConfirmLeaveFiles())
        {
            return;
        }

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

        await CompareAsync(reloadFromDisk: true);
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
        if (!_forceClosing)
        {
            if (!ConfirmLeaveFiles())
            {
                e.Cancel = true;
                return;
            }

            _forceClosing = true;
        }

        _rediffTimer.Stop();
        _cts?.Cancel();
        ColorTheme.ThemeChanged -= OnThemeChanged;
    }
}
