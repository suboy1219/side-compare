using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SideCompare.Diff;

namespace SideCompare.Ui;

public sealed class DiffEditor : Grid
{
    private sealed class EditorPalette
    {
        public Brush? RemovedBg;
        public Brush? AddedBg;
        public Brush? ChangedBg;
        public Brush? RemovedAccent;
        public Brush? AddedAccent;
        public Brush? ChangedAccent;
        public Brush? RemovedRun;
        public Brush? AddedRun;
        public Brush? SearchMatch;
        public Brush? SearchCurrent;
        public Brush? LineNumber;
    }

    private readonly TextBox _input = new();
    private readonly OverlayLayer _overlay;
    private readonly GutterLayer _gutter;
    private ScrollViewer? _scrollViewer;
    private readonly List<int> _lineStarts = new();
    private readonly List<int> _lineLengths = new();
    private DiffLineDecoration?[] _decorations = Array.Empty<DiffLineDecoration?>();
    private IReadOnlyDictionary<int, List<TextSpan>>? _searchSpans;
    private (int Line, TextSpan Span)? _currentSearch;
    private EditorPalette _palette = new();
    private bool _suppressDocumentChanged;
    private double _verticalOffset;
    private double _horizontalOffset;
    private double _extentHeight;
    private double _viewportHeight;
    private double _lineHeight = 15.5;
    private bool _lineHeightMeasured;
    private bool _lineHeightFallbackDone;
    private readonly Dictionary<(int Line, int Start, int End), (double Left, double Right)> _spanRectCache = new();
    private double _spanCacheHorizontalOffset;
    private const int MaxSpanRectCacheEntries = 32768;

    public DiffEditor()
    {
        Background = Brushes.Transparent;
        ClipToBounds = true;
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _gutter = new GutterLayer(this);
        SetColumn(_gutter, 0);
        Children.Add(_gutter);

        var surface = new Grid { ClipToBounds = true };
        _overlay = new OverlayLayer(this);
        Panel.SetZIndex(_overlay, 0);
        surface.Children.Add(_overlay);
        Panel.SetZIndex(_input, 1);
        surface.Children.Add(_input);
        SetColumn(surface, 1);
        Children.Add(surface);

        InitializeInput();
        UpdateLineIndex();
        UpdateGutterWidth();
        Loaded += OnLoaded;
        SizeChanged += (_, _) => InvalidateLayers();
    }

    public event EventHandler? DocumentChanged;
    public event EventHandler? ViewChanged;
    public event EventHandler? EditorGotFocus;

    public bool IsLeftSide { get; set; }

    public string Text => _input.Text;

    public int DisplayLineCount => _lineStarts.Count;

    public int FileLineCount
    {
        get
        {
            if (_input.Text.Length == 0)
            {
                return 0;
            }

            return TextFileLines.EndsWithNewline(_input.Text) ? Math.Max(0, _lineStarts.Count - 1) : _lineStarts.Count;
        }
    }

    public double ScrollExtentHeight => _extentHeight > 0 ? _extentHeight : _lineStarts.Count * _lineHeight;

    public double ScrollViewportHeight => EffectiveViewportHeight;

    public double VerticalScrollOffset => _verticalOffset;

    public double LineHeight => _lineHeight;

    public bool EndsWithNewline => TextFileLines.EndsWithNewline(_input.Text);

    public bool HasSelection => _input.SelectionLength > 0;

    public bool IsReadOnly
    {
        get => _input.IsReadOnly;
        set => _input.IsReadOnly = value;
    }

    public string[] GetFileLines() => TextFileLines.Split(_input.Text);

    public void SetText(string? text)
    {
        _suppressDocumentChanged = true;
        try
        {
            _input.IsUndoEnabled = false;
            try
            {
                _input.Text = text ?? string.Empty;
                _input.Select(0, 0);
            }
            finally
            {
                _input.IsUndoEnabled = true;
            }
        }
        finally
        {
            _suppressDocumentChanged = false;
        }

        _decorations = Array.Empty<DiffLineDecoration?>();
        _searchSpans = null;
        _currentSearch = null;
        UpdateLineIndex();
        UpdateGutterWidth();
        _verticalOffset = 0;
        _horizontalOffset = 0;
        _extentHeight = 0;
        InvalidateLayers();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            ScrollToVerticalOffset(0);
            ScrollToHorizontalOffset(0);
            InvalidateLayers();
        }));
    }

    public void ReplaceAllTextUndoable(string text, double? restoreVerticalOffset = null)
    {
        double savedOffset = restoreVerticalOffset ?? _verticalOffset;
        _input.BeginChange();
        try
        {
            _input.SelectAll();
            _input.SelectedText = text;
            _input.Select(0, 0);
        }
        finally
        {
            _input.EndChange();
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            ScrollToVerticalOffset(savedOffset);
            InvalidateLayers();
        }));
    }

    public void SetLayout(DiffSideLayout layout)
    {
        _decorations = layout.Decorations;
        InvalidateLayers();
    }

    public void SetSearchHighlights(
        IReadOnlyDictionary<int, List<TextSpan>>? spansByLine,
        (int Line, TextSpan Span)? current)
    {
        _searchSpans = spansByLine;
        _currentSearch = current;
        _overlay.InvalidateVisual();
    }

    public void ClearSearchHighlights() => SetSearchHighlights(null, null);

    public void RefreshTheme()
    {
        LoadPalette();
        InvalidateLayers();
    }

    public bool FocusInput() => _input.Focus();

    public bool IsInputFocused => _input.IsKeyboardFocused;

    public void SelectAll()
    {
        ScrollViewer? scroll = GetScrollViewer();
        double verticalOffset = scroll?.VerticalOffset ?? _verticalOffset;
        double horizontalOffset = scroll?.HorizontalOffset ?? _horizontalOffset;
        _input.SelectAll();
        if (scroll == null)
        {
            _verticalOffset = verticalOffset;
            _horizontalOffset = horizontalOffset;
            return;
        }

        scroll.ScrollToVerticalOffset(verticalOffset);
        scroll.ScrollToHorizontalOffset(horizontalOffset);
    }

    public void CopySelection()
    {
        if (_input.SelectionLength > 0)
        {
            _input.Copy();
        }
    }

    public void SelectTextRange(int line, int offset, int length)
    {
        if (_lineStarts.Count == 0)
        {
            return;
        }

        int lineIndex = Math.Clamp(line, 0, _lineStarts.Count - 1);
        int lineLength = _lineLengths[lineIndex];
        int start = _lineStarts[lineIndex] + Math.Clamp(offset, 0, lineLength);
        int end = Math.Min(_lineStarts[lineIndex] + lineLength, start + Math.Max(0, length));
        _input.Select(start, Math.Max(0, end - start));
        ScrollToLine(lineIndex, 0.34);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => EnsureCharacterVisible(start)));
    }

    public void SetCaretToLine(int line, int offset = 0, bool scrollToLine = false, double anchorRatio = 0.34)
    {
        if (_lineStarts.Count == 0)
        {
            return;
        }

        int lineIndex = Math.Clamp(line, 0, _lineStarts.Count - 1);
        int position = _lineStarts[lineIndex] + Math.Clamp(offset, 0, _lineLengths[lineIndex]);
        _input.Select(position, 0);
        if (scrollToLine)
        {
            ScrollToLine(lineIndex, anchorRatio);
        }
    }

    public void ScrollToLine(int line, double anchorRatio)
    {
        int lineIndex = ClampDisplayLine(line);
        double target = _input.Padding.Top + lineIndex * _lineHeight - EffectiveViewportHeight * anchorRatio;
        ScrollToVerticalOffset(target);
    }

    public void ScrollToTop() => ScrollToVerticalOffset(0);

    public void ScrollToLineFraction(int line, double fraction)
    {
        int lineIndex = ClampDisplayLine(line);
        double target = _input.Padding.Top + lineIndex * _lineHeight + Math.Clamp(fraction, 0, _lineHeight);
        ScrollToVerticalOffset(target);
    }

    public (int Line, double Fraction) GetTopVisibleLineAndFraction()
    {
        if (_lineStarts.Count == 0)
        {
            return (0, 0);
        }

        double position = Math.Max(0, _verticalOffset - _input.Padding.Top);
        int line = Math.Clamp((int)Math.Floor(position / _lineHeight), 0, _lineStarts.Count - 1);
        double fraction = position - line * _lineHeight;
        return (line, Math.Clamp(fraction, 0, _lineHeight));
    }

    public int GetAnchorLine(double anchorRatio)
    {
        if (_lineStarts.Count == 0)
        {
            return 0;
        }

        double position = _verticalOffset + EffectiveViewportHeight * anchorRatio - _input.Padding.Top;
        return Math.Clamp((int)Math.Floor(position / _lineHeight), 0, _lineStarts.Count - 1);
    }

    public bool TryGetLineViewportTop(int line, out double top)
    {
        int lineIndex = ClampDisplayLine(line);
        if (TryGetLineRect(lineIndex, out Rect rect)
            && rect.Top > -rect.Height * 2
            && rect.Top < EffectiveViewportHeight + rect.Height * 2)
        {
            top = rect.Top;
            return top + rect.Height > 0 && top < EffectiveViewportHeight;
        }

        top = _input.Padding.Top + lineIndex * _lineHeight - _verticalOffset;
        return top + _lineHeight > 0 && top < EffectiveViewportHeight;
    }

    private void InitializeInput()
    {
        _input.AcceptsReturn = true;
        _input.AcceptsTab = true;
        _input.TextWrapping = TextWrapping.NoWrap;
        _input.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        _input.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        _input.BorderThickness = new Thickness(0);
        _input.Padding = new Thickness(10, 6, 18, 18);
        _input.FontSize = 13;
        _input.Background = Brushes.Transparent;
        _input.BorderBrush = Brushes.Transparent;
        _input.SetResourceReference(Control.FontFamilyProperty, "MonoFont");
        _input.SetResourceReference(Control.ForegroundProperty, "InkBrush");
        _input.SetResourceReference(TextBox.CaretBrushProperty, "InkBrush");
        _input.SetResourceReference(TextBox.SelectionBrushProperty, "TextSelectionBrush");
        _input.SelectionOpacity = 0.72;
        _input.UndoLimit = 1000;
        _input.Cursor = Cursors.IBeam;
        TextOptions.SetTextFormattingMode(_input, TextFormattingMode.Ideal);
        SpellCheck.SetIsEnabled(_input, false);
        _input.ContextMenu = BuildContextMenu();
        _gutter.ContextMenu = BuildContextMenu();
        _input.TextChanged += OnInputTextChanged;
        _input.PreviewKeyDown += OnInputPreviewKeyDown;
        _input.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnInputScrollChanged));
        _input.GotKeyboardFocus += (_, _) => EditorGotFocus?.Invoke(this, EventArgs.Empty);
        _input.SelectionChanged += (_, _) => _overlay.InvalidateVisual();
        _gutter.MouseWheel += OnGutterMouseWheel;
    }

    private void OnInputPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SelectAll();
            e.Handled = true;
        }
    }

    private ContextMenu BuildContextMenu()
    {
        var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
        AddCommand(menu, "剪切", "Ctrl+X", ApplicationCommands.Cut);
        AddCommand(menu, "复制", "Ctrl+C", ApplicationCommands.Copy);
        AddCommand(menu, "粘贴", "Ctrl+V", ApplicationCommands.Paste);
        var selectAll = new MenuItem { Header = "全选", InputGestureText = "Ctrl+A" };
        selectAll.Click += (_, _) => SelectAll();
        menu.Items.Add(selectAll);
        menu.Items.Add(new Separator());
        AddCommand(menu, "撤销", "Ctrl+Z", ApplicationCommands.Undo);
        AddCommand(menu, "重做", "Ctrl+Y", ApplicationCommands.Redo);
        return menu;
    }

    private void AddCommand(ContextMenu menu, string header, string gesture, RoutedUICommand command)
    {
        menu.Items.Add(new MenuItem
        {
            Header = header,
            InputGestureText = gesture,
            Command = command,
            CommandTarget = _input
        });
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        LoadPalette();
        _input.ApplyTemplate();
        _input.UpdateLayout();
        CaptureLineHeight();
        UpdateViewportFromScrollViewer();
        UpdateGutterWidth();
        InvalidateLayers();
    }

    private void LoadPalette()
    {
        _palette = new EditorPalette
        {
            RemovedBg = FindBrush("RemovedBgBrush"),
            AddedBg = FindBrush("AddedBgBrush"),
            ChangedBg = FindBrush("ChangedBgBrush"),
            RemovedAccent = FindBrush("RemovedAccentBrush"),
            AddedAccent = FindBrush("AddedAccentBrush"),
            ChangedAccent = FindBrush("ChangedAccentBrush"),
            RemovedRun = FindBrush("RemovedRunBrush"),
            AddedRun = FindBrush("AddedRunBrush"),
            SearchMatch = FindBrush("SearchMatchBrush"),
            SearchCurrent = FindBrush("SearchCurrentBrush"),
            LineNumber = FindBrush("LineNumberBrush")
        };
    }

    private Brush? FindBrush(string key) =>
        TryFindResource(key) as Brush ?? Application.Current?.TryFindResource(key) as Brush;

    private void OnGutterMouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        ScrollToVerticalOffset(_verticalOffset - Math.Sign(e.Delta) * _lineHeight * 3);
    }

    private void OnInputTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressDocumentChanged)
        {
            return;
        }

        UpdateLineIndex();
        UpdateGutterWidth();
        InvalidateLayers();
        DocumentChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnInputScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        _verticalOffset = e.VerticalOffset;
        _horizontalOffset = e.HorizontalOffset;
        _extentHeight = e.ExtentHeight;
        _viewportHeight = e.ViewportHeight;
        CaptureLineHeight();
        InvalidateLayers();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateViewportFromScrollViewer()
    {
        ScrollViewer? scroll = GetScrollViewer();
        if (scroll == null)
        {
            return;
        }

        _verticalOffset = scroll.VerticalOffset;
        _horizontalOffset = scroll.HorizontalOffset;
        _extentHeight = scroll.ExtentHeight;
        _viewportHeight = scroll.ViewportHeight;
    }

    private void CaptureLineHeight()
    {
        if (_lineHeightMeasured)
        {
            return;
        }

        if (TryGetLineRectRaw(0, out Rect rect) && rect.Height > 4 && rect.Height < 80)
        {
            _lineHeight = rect.Height;
            _lineHeightMeasured = true;
            return;
        }

        if (_lineHeightFallbackDone)
        {
            return;
        }

        _lineHeightFallbackDone = true;
        FontFamily family = TryFindResource("MonoFont") as FontFamily
            ?? new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI");
        var formatted = new FormattedText(
            "Mg中",
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            _input.FontSize,
            Brushes.Black,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        _lineHeight = Math.Max(12, formatted.Height);
    }

    private void UpdateLineIndex()
    {
        _spanRectCache.Clear();
        _spanCacheHorizontalOffset = _horizontalOffset;
        _lineStarts.Clear();
        _lineLengths.Clear();
        string text = _input.Text;
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r')
            {
                AddLine(start, i - start);
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                start = i + 1;
            }
            else if (c == '\n')
            {
                AddLine(start, i - start);
                start = i + 1;
            }
        }

        AddLine(start, text.Length - start);

        void AddLine(int lineStart, int length)
        {
            _lineStarts.Add(lineStart);
            _lineLengths.Add(length);
        }
    }

    private void UpdateGutterWidth()
    {
        int digits = Math.Max(1, _lineStarts.Count.ToString(CultureInfo.InvariantCulture).Length);
        double width = Math.Clamp(16 + digits * 8.2, 48, 86);
        if (double.IsNaN(_gutter.Width) || Math.Abs(_gutter.Width - width) > 0.1)
        {
            _gutter.Width = width;
        }
    }

    private void InvalidateLayers()
    {
        _overlay?.InvalidateVisual();
        _gutter?.InvalidateVisual();
    }

    private int ClampDisplayLine(int line) =>
        _lineStarts.Count == 0 ? 0 : Math.Clamp(line, 0, _lineStarts.Count - 1);

    private double EffectiveViewportHeight
    {
        get
        {
            if (_viewportHeight > 1)
            {
                return _viewportHeight;
            }

            return Math.Max(1, _input.ActualHeight - 22);
        }
    }

    private (int First, int Last) GetVisibleLineRange()
    {
        if (_lineStarts.Count == 0)
        {
            return (0, -1);
        }

        double topPadding = _input.Padding.Top;
        int first = Math.Max(0, (int)Math.Floor((_verticalOffset - topPadding) / _lineHeight) - 2);
        int last = Math.Min(
            _lineStarts.Count - 1,
            (int)Math.Ceiling((_verticalOffset + EffectiveViewportHeight - topPadding) / _lineHeight) + 2);
        return first > last ? (0, -1) : (first, last);
    }

    private bool TryGetLineRect(int lineIndex, out Rect rect)
    {
        if (lineIndex < 0 || lineIndex >= _lineStarts.Count)
        {
            rect = Rect.Empty;
            return false;
        }

        if (_lineHeightMeasured)
        {
            double top = _input.Padding.Top + lineIndex * _lineHeight - _verticalOffset;
            rect = new Rect(_input.Padding.Left, top, Math.Max(0, ActualWidth), _lineHeight);
            return true;
        }

        if (!TryGetLineRectRaw(lineIndex, out rect))
        {
            return false;
        }

        if (rect.Height > 4 && rect.Height < 80)
        {
            _lineHeight = rect.Height;
            _lineHeightMeasured = true;
        }

        return true;
    }

    private bool TryGetLineRectRaw(int lineIndex, out Rect rect)
    {
        rect = Rect.Empty;
        if (lineIndex < 0 || lineIndex >= _lineStarts.Count)
        {
            return false;
        }

        string text = _input.Text;
        int start = Math.Min(_lineStarts[lineIndex], text.Length);
        rect = _input.GetRectFromCharacterIndex(start, false);
        if (!IsUsableRect(rect))
        {
            rect = _input.GetRectFromCharacterIndex(start, true);
        }

        return IsUsableRect(rect);
    }

    private static bool IsUsableRect(Rect rect) =>
        !rect.IsEmpty
        && !double.IsNaN(rect.X)
        && !double.IsNaN(rect.Y)
        && !double.IsInfinity(rect.X)
        && !double.IsInfinity(rect.Y)
        && rect.Height > 0.5
        && rect.Height < 500;

    private bool TryGetSpanRect(int lineIndex, TextSpan span, out double left, out double right)
    {
        left = 0;
        right = 0;
        if (lineIndex < 0 || lineIndex >= _lineStarts.Count)
        {
            return false;
        }

        if (Math.Abs(_spanCacheHorizontalOffset - _horizontalOffset) > 0.01)
        {
            _spanRectCache.Clear();
            _spanCacheHorizontalOffset = _horizontalOffset;
        }

        var key = (lineIndex, span.Start, span.End);
        if (_spanRectCache.TryGetValue(key, out (double Left, double Right) cached))
        {
            left = cached.Left;
            right = cached.Right;
            return right > left;
        }

        string text = _input.Text;
        int lineStart = _lineStarts[lineIndex];
        int lineLength = _lineLengths[lineIndex];
        int start = Math.Clamp(span.Start, 0, lineLength);
        int end = Math.Clamp(span.End, 0, lineLength);
        if (end <= start)
        {
            return false;
        }

        int absoluteStart = lineStart + start;
        int absoluteEnd = lineStart + end;
        Rect startRect = _input.GetRectFromCharacterIndex(absoluteStart, false);
        Rect endRect = absoluteEnd < text.Length
            ? _input.GetRectFromCharacterIndex(absoluteEnd, false)
            : _input.GetRectFromCharacterIndex(text.Length, true);
        if (!IsUsableRect(startRect))
        {
            return false;
        }

        double endX = IsUsableRect(endRect) ? endRect.X : startRect.X;
        double x1 = Math.Min(startRect.X, endX);
        double x2 = Math.Max(startRect.X, endX);
        if (x2 - x1 < 1)
        {
            return false;
        }

        left = Math.Max(0, x1);
        right = x2;
        if (right <= left)
        {
            return false;
        }

        if (_spanRectCache.Count >= MaxSpanRectCacheEntries)
        {
            _spanRectCache.Clear();
        }

        _spanRectCache[key] = (left, right);
        return true;
    }

    private void ScrollToVerticalOffset(double offset)
    {
        double scrollable = Math.Max(0, ScrollExtentHeight - EffectiveViewportHeight);
        double clamped = Math.Clamp(offset, 0, scrollable);
        ScrollViewer? scroll = GetScrollViewer();
        if (scroll != null)
        {
            scroll.ScrollToVerticalOffset(clamped);
        }
        else
        {
            _verticalOffset = clamped;
        }
    }

    private void ScrollToHorizontalOffset(double offset)
    {
        ScrollViewer? scroll = GetScrollViewer();
        scroll?.ScrollToHorizontalOffset(offset);
    }

    private void EnsureCharacterVisible(int charIndex)
    {
        int index = Math.Clamp(charIndex, 0, _input.Text.Length);
        Rect rect = _input.GetRectFromCharacterIndex(index, false);
        if (!IsUsableRect(rect))
        {
            return;
        }

        ScrollViewer? scroll = GetScrollViewer();
        if (scroll == null)
        {
            return;
        }

        double viewLeft = _horizontalOffset;
        double viewRight = _horizontalOffset + Math.Max(1, scroll.ViewportWidth);
        const double margin = 32;
        if (rect.X < viewLeft + margin)
        {
            scroll.ScrollToHorizontalOffset(Math.Max(0, rect.X - margin));
        }
        else if (rect.X > viewRight - margin)
        {
            scroll.ScrollToHorizontalOffset(rect.X - Math.Max(1, scroll.ViewportWidth) + margin);
        }
    }

    internal DiffLineDecoration? GetDecoration(int lineIndex) =>
        lineIndex >= 0 && lineIndex < _decorations.Length ? _decorations[lineIndex] : null;

    internal IReadOnlyList<TextSpan>? GetSearchSpans(int lineIndex) =>
        _searchSpans != null && _searchSpans.TryGetValue(lineIndex, out List<TextSpan>? spans) ? spans : null;

    internal TextSpan? GetCurrentSearchSpan(int lineIndex) =>
        _currentSearch is { } current && current.Line == lineIndex ? current.Span : null;

    internal Brush? GetLineBackground(RowKind kind) => kind switch
    {
        RowKind.Changed => _palette.ChangedBg,
        RowKind.LeftOnly => IsLeftSide ? _palette.RemovedBg : null,
        RowKind.RightOnly => IsLeftSide ? null : _palette.AddedBg,
        _ => null
    };

    internal Brush? GetLineAccent(RowKind kind) => kind switch
    {
        RowKind.Changed => _palette.ChangedAccent,
        RowKind.LeftOnly => _palette.RemovedAccent,
        RowKind.RightOnly => _palette.AddedAccent,
        _ => null
    };

    internal Brush? WordHighlightBrush => IsLeftSide ? _palette.RemovedRun : _palette.AddedRun;

    internal Brush? SearchMatchBrush => _palette.SearchMatch;

    internal Brush? CurrentSearchBrush => _palette.SearchCurrent;

    internal Brush? LineNumberBrush => _palette.LineNumber;

    internal FontFamily EditorFontFamily => _input.FontFamily;

    internal double TopPadding => _input.Padding.Top;

    private static T? FindVisualChild<T>(DependencyObject root) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                return match;
            }

            T? nested = FindVisualChild<T>(child);
            if (nested != null)
            {
                return nested;
            }
        }

        return null;
    }

    private ScrollViewer? GetScrollViewer() => _scrollViewer ??= FindVisualChild<ScrollViewer>(_input);

    private sealed class OverlayLayer : FrameworkElement
    {
        private readonly DiffEditor _owner;

        public OverlayLayer(DiffEditor owner)
        {
            _owner = owner;
            IsHitTestVisible = false;
            SnapsToDevicePixels = true;
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            if (_owner._lineStarts.Count == 0 || ActualWidth <= 0)
            {
                return;
            }

            var (first, last) = _owner.GetVisibleLineRange();
            double viewportBottom = _owner.EffectiveViewportHeight;
            for (int line = first; line <= last; line++)
            {
                if (!_owner.TryGetLineRect(line, out Rect lineRect))
                {
                    continue;
                }

                if (lineRect.Bottom < -1 || lineRect.Top > viewportBottom + 1)
                {
                    continue;
                }

                DiffLineDecoration? decoration = _owner.GetDecoration(line);
                if (decoration is { } dec)
                {
                    Brush? background = _owner.GetLineBackground(dec.Kind);
                    if (background != null)
                    {
                        drawingContext.DrawRectangle(background, null, new Rect(0, lineRect.Top, ActualWidth, lineRect.Height));
                    }

                    Brush? changedBrush = _owner.WordHighlightBrush;
                    if (changedBrush != null && dec.ChangedSpans is { Count: > 0 } changedSpans)
                    {
                        DrawSpans(drawingContext, line, lineRect, changedSpans, changedBrush);
                    }
                }

                IReadOnlyList<TextSpan>? searchSpans = _owner.GetSearchSpans(line);
                if (searchSpans != null && _owner.SearchMatchBrush != null)
                {
                    DrawSpans(drawingContext, line, lineRect, searchSpans, _owner.SearchMatchBrush);
                }

                if (_owner.GetCurrentSearchSpan(line) is { } current && _owner.CurrentSearchBrush != null)
                {
                    DrawSpan(drawingContext, line, lineRect, current, _owner.CurrentSearchBrush);
                }
            }
        }

        private void DrawSpans(
            DrawingContext drawingContext,
            int line,
            Rect lineRect,
            IReadOnlyList<TextSpan> spans,
            Brush brush)
        {
            foreach (TextSpan span in spans)
            {
                DrawSpan(drawingContext, line, lineRect, span, brush);
            }
        }

        private void DrawSpan(DrawingContext drawingContext, int line, Rect lineRect, TextSpan span, Brush brush)
        {
            if (!_owner.TryGetSpanRect(line, span, out double left, out double right))
            {
                return;
            }

            double top = lineRect.Top + 1;
            double height = Math.Max(2, lineRect.Height - 2);
            drawingContext.DrawRectangle(brush, null, new Rect(left, top, right - left, height));
        }
    }

    private sealed class GutterLayer : FrameworkElement
    {
        private readonly DiffEditor _owner;
        private readonly Dictionary<int, FormattedText> _lineLabels = new();
        private Brush? _labelBrush;
        private FontFamily? _labelFontFamily;
        private double _labelPixelsPerDip;
        private Typeface? _labelTypeface;
        private const int MaxCachedLineLabels = 8192;

        public GutterLayer(DiffEditor owner)
        {
            _owner = owner;
            SnapsToDevicePixels = true;
            ClipToBounds = true;
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            if (_owner._lineStarts.Count == 0 || ActualWidth <= 0)
            {
                return;
            }

            double viewportHeight = _owner.EffectiveViewportHeight;
            drawingContext.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, viewportHeight)));
            try
            {
                double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                Brush labelBrush = _owner.LineNumberBrush ?? Brushes.Gray;
                FontFamily fontFamily = _owner.EditorFontFamily;
                if (_labelTypeface == null
                    || !ReferenceEquals(_labelBrush, labelBrush)
                    || !Equals(_labelFontFamily, fontFamily)
                    || Math.Abs(_labelPixelsPerDip - pixelsPerDip) > 0.001)
                {
                    _lineLabels.Clear();
                    _labelBrush = labelBrush;
                    _labelFontFamily = fontFamily;
                    _labelPixelsPerDip = pixelsPerDip;
                    _labelTypeface = new Typeface(
                        fontFamily,
                        FontStyles.Normal,
                        FontWeights.Normal,
                        FontStretches.Normal);
                }

                var (first, last) = _owner.GetVisibleLineRange();
                for (int line = first; line <= last; line++)
                {
                    if (!_owner.TryGetLineRect(line, out Rect rect))
                    {
                        continue;
                    }

                    if (rect.Bottom < 0 || rect.Top > viewportHeight)
                    {
                        continue;
                    }

                    DiffLineDecoration? decoration = _owner.GetDecoration(line);
                    if (decoration is { } dec)
                    {
                        Brush? accent = _owner.GetLineAccent(dec.Kind);
                        if (accent != null)
                        {
                            drawingContext.DrawRectangle(accent, null, new Rect(ActualWidth - 3, rect.Top, 3, rect.Height));
                        }
                    }

                    if (!_lineLabels.TryGetValue(line, out FormattedText? label))
                    {
                        if (_lineLabels.Count >= MaxCachedLineLabels)
                        {
                            _lineLabels.Clear();
                        }

                        label = new FormattedText(
                            (line + 1).ToString(CultureInfo.InvariantCulture),
                            CultureInfo.CurrentUICulture,
                            FlowDirection.LeftToRight,
                            _labelTypeface,
                            11.5,
                            labelBrush,
                            pixelsPerDip);
                        _lineLabels[line] = label;
                    }

                    double x = Math.Max(2, ActualWidth - 11 - label.Width);
                    double y = rect.Top + (rect.Height - label.Height) / 2;
                    drawingContext.DrawText(label, new Point(x, y));
                }
            }
            finally
            {
                drawingContext.Pop();
            }
        }
    }
}
