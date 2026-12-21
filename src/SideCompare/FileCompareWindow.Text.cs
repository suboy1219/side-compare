using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using SideCompare.Diff;
using SideCompare.Ui;

namespace SideCompare;

public partial class FileCompareWindow
{
    private sealed class TextSelectionState
    {
        public int AnchorRow = -1;
        public int AnchorOffset;
        public int FocusRow = -1;
        public int FocusOffset;

        public bool HasSelection => AnchorRow >= 0
            && FocusRow >= 0
            && (AnchorRow != FocusRow || AnchorOffset != FocusOffset);

        public (int Row, int Offset) Start => Compare(AnchorRow, AnchorOffset, FocusRow, FocusOffset) <= 0
            ? (AnchorRow, AnchorOffset)
            : (FocusRow, FocusOffset);

        public (int Row, int Offset) End => Compare(AnchorRow, AnchorOffset, FocusRow, FocusOffset) <= 0
            ? (FocusRow, FocusOffset)
            : (AnchorRow, AnchorOffset);

        public void Clear()
        {
            AnchorRow = -1;
            AnchorOffset = 0;
            FocusRow = -1;
            FocusOffset = 0;
        }

        private static int Compare(int rowA, int offsetA, int rowB, int offsetB)
        {
            int row = rowA.CompareTo(rowB);
            return row != 0 ? row : offsetA.CompareTo(offsetB);
        }
    }

    private readonly record struct SearchMatch(int Row, TextSpan Span);

    private sealed class PaneSearchState
    {
        public bool IsOpen;
        public List<SearchMatch> Matches = new();
        public Dictionary<int, List<TextSpan>> ByRow = new();
        public int CurrentIndex = -1;

        public SearchMatch? Current => CurrentIndex >= 0 && CurrentIndex < Matches.Count
            ? Matches[CurrentIndex]
            : null;

        public void ResetMatches()
        {
            Matches.Clear();
            ByRow.Clear();
            CurrentIndex = -1;
        }
    }

    private readonly TextSelectionState _leftSelection = new();
    private readonly TextSelectionState _rightSelection = new();
    private readonly PaneSearchState _leftSearch = new();
    private readonly PaneSearchState _rightSearch = new();
    private string?[] _leftLineTexts = Array.Empty<string?>();
    private string?[] _rightLineTexts = Array.Empty<string?>();
    private bool _activeSideIsLeft = true;
    private bool _selectionDragging;
    private bool _selectionDragLeft;
    private bool _selectionDragMoved;
    private Point _selectionDragStart;
    private bool _pendingSearchRefresh;
    private bool _highlightRefreshQueued;

    private bool HasActiveTextHighlights => _leftSelection.HasSelection
        || _rightSelection.HasSelection
        || (_leftSearch.IsOpen && LeftSearchBox.Text.Length > 0)
        || (_rightSearch.IsOpen && RightSearchBox.Text.Length > 0);

    private ListBox GetList(bool left) => left ? LeftList : RightList;

    private TextBox GetSearchBox(bool left) => left ? LeftSearchBox : RightSearchBox;

    private PaneSearchState GetSearchState(bool left) => left ? _leftSearch : _rightSearch;

    private TextSelectionState GetSelectionState(bool left) => left ? _leftSelection : _rightSelection;

    private string? GetLineText(int row, bool left)
    {
        string?[] lines = left ? _leftLineTexts : _rightLineTexts;
        return row >= 0 && row < lines.Length ? lines[row] : null;
    }

    private void PrepareTextStateForCompare(IReadOnlyList<object> rows)
    {
        CancelSelectionDrag();
        _leftSelection.Clear();
        _rightSelection.Clear();
        _leftSearch.ResetMatches();
        _rightSearch.ResetMatches();
        BuildLineTexts(rows);
        UpdateSearchCount(true);
        UpdateSearchCount(false);
        UpdateSearchPlaceholder(true);
        UpdateSearchPlaceholder(false);
        _pendingSearchRefresh = (_leftSearch.IsOpen && LeftSearchBox.Text.Length > 0)
            || (_rightSearch.IsOpen && RightSearchBox.Text.Length > 0);
    }

    private void BuildLineTexts(IReadOnlyList<object> rows)
    {
        int count = rows.Count;
        _leftLineTexts = new string?[count];
        _rightLineTexts = new string?[count];
        if (_hexDiff != null)
        {
            for (int i = 0; i < count; i++)
            {
                var row = _hexDiff.Rows[i];
                _leftLineTexts[i] = row.Left == null ? null : HexTextBuilder.GetDisplayText(row.Left);
                _rightLineTexts[i] = row.Right == null ? null : HexTextBuilder.GetDisplayText(row.Right);
            }

            return;
        }

        if (_diff != null)
        {
            for (int i = 0; i < count; i++)
            {
                var row = _diff.Rows[i];
                _leftLineTexts[i] = row.Left?.Text;
                _rightLineTexts[i] = row.Right?.Text;
            }
        }
    }

    private void SchedulePostResetRefresh()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            LeftList.UpdateLayout();
            RightList.UpdateLayout();
            RefreshVisibleHighlights(true);
            RefreshVisibleHighlights(false);
            if (_pendingSearchRefresh)
            {
                _pendingSearchRefresh = false;
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(RunPendingSearches));
            }
        }));
    }

    private void RunPendingSearches()
    {
        bool firstLeft = !_activeSideIsLeft;
        if (GetSearchState(firstLeft).IsOpen && GetSearchBox(firstLeft).Text.Length > 0)
        {
            RunSearch(firstLeft, selectCurrent: true);
        }

        bool secondLeft = _activeSideIsLeft;
        if (GetSearchState(secondLeft).IsOpen && GetSearchBox(secondLeft).Text.Length > 0)
        {
            RunSearch(secondLeft, selectCurrent: true);
        }
    }

    private void OpenSearch(bool left, bool selectAllBox = true)
    {
        _activeSideIsLeft = left;
        var state = GetSearchState(left);
        bool alreadyOpen = state.IsOpen;
        state.IsOpen = true;
        if (left)
        {
            LeftHeaderPanel.Visibility = Visibility.Collapsed;
            LeftSearchPanel.Visibility = Visibility.Visible;
        }
        else
        {
            RightHeaderPanel.Visibility = Visibility.Collapsed;
            RightSearchPanel.Visibility = Visibility.Visible;
        }

        TextBox box = GetSearchBox(left);
        box.Focus();
        if (selectAllBox && box.Text.Length > 0)
        {
            box.SelectAll();
        }
        else
        {
            box.CaretIndex = box.Text.Length;
        }

        UpdateSearchPlaceholder(left);
        if (alreadyOpen)
        {
            UpdateSearchCount(left);
            return;
        }

        if (box.Text.Length > 0)
        {
            RunSearch(left, selectCurrent: true);
        }
        else
        {
            UpdateSearchCount(left);
            RefreshVisibleHighlights(left);
        }
    }

    private void CloseSearch(bool left, bool focusList)
    {
        var state = GetSearchState(left);
        if (!state.IsOpen)
        {
            if (focusList)
            {
                GetList(left).Focus();
            }

            return;
        }

        state.IsOpen = false;
        state.ResetMatches();
        if (left)
        {
            LeftSearchPanel.Visibility = Visibility.Collapsed;
            LeftHeaderPanel.Visibility = Visibility.Visible;
        }
        else
        {
            RightSearchPanel.Visibility = Visibility.Collapsed;
            RightHeaderPanel.Visibility = Visibility.Visible;
        }

        UpdateSearchCount(left);
        RefreshVisibleHighlights(left);
        if (focusList)
        {
            GetList(left).Focus();
        }
    }

    private bool CloseOpenSearchFromWindow()
    {
        bool left;
        if (_leftSearch.IsOpen && _rightSearch.IsOpen)
        {
            UpdateActiveSideFromFocus();
            left = _activeSideIsLeft;
        }
        else if (_leftSearch.IsOpen)
        {
            left = true;
        }
        else if (_rightSearch.IsOpen)
        {
            left = false;
        }
        else
        {
            return false;
        }

        CloseSearch(left, focusList: false);
        return true;
    }

    private void RunSearch(bool left, bool selectCurrent)
    {
        var state = GetSearchState(left);
        TextBox box = GetSearchBox(left);
        string query = box.Text;
        state.ResetMatches();
        if (query.Length > 0 && RowCount > 0)
        {
            for (int row = 0; row < RowCount; row++)
            {
                string? line = GetLineText(row, left);
                if (string.IsNullOrEmpty(line))
                {
                    continue;
                }

                var spans = TextMatchFinder.FindAll(line, query);
                if (spans.Count == 0)
                {
                    continue;
                }

                state.ByRow[row] = spans;
                foreach (var span in spans)
                {
                    state.Matches.Add(new SearchMatch(row, span));
                }
            }

            if (state.Matches.Count > 0)
            {
                int startRow = GetSearchStartRow(left);
                int index = state.Matches.FindIndex(match => match.Row >= startRow);
                state.CurrentIndex = index >= 0 ? index : 0;
            }
        }

        UpdateSearchCount(left);
        RefreshVisibleHighlights(left);
        if (state.Matches.Count > 0 && selectCurrent)
        {
            SelectCurrentSearchMatch(left);
        }
    }

    private int GetSearchStartRow(bool left)
    {
        var scroll = FindScrollViewer(GetList(left));
        if (scroll != null && RowCount > 0)
        {
            double anchor = scroll.VerticalOffset + scroll.ViewportHeight * CurrentHunkAnchorRatio;
            return Math.Clamp((int)Math.Floor(anchor / DiffRowHeight), 0, RowCount - 1);
        }

        return 0;
    }

    private void NavigateSearch(bool left, int delta)
    {
        var state = GetSearchState(left);
        if (state.Matches.Count == 0)
        {
            return;
        }

        _activeSideIsLeft = left;
        int count = state.Matches.Count;
        int next = state.CurrentIndex < 0 ? (delta > 0 ? 0 : count - 1) : state.CurrentIndex + delta;
        state.CurrentIndex = ((next % count) + count) % count;
        UpdateSearchCount(left);
        RefreshVisibleHighlights(left);
        SelectCurrentSearchMatch(left);
    }

    private void SelectCurrentSearchMatch(bool left)
    {
        var state = GetSearchState(left);
        if (state.Current is not { } match)
        {
            return;
        }

        _activeSideIsLeft = left;
        SetSelection(left, match.Row, match.Span.Start, match.Row, match.Span.End, clearOther: true);
        UpdateSearchCount(left);
        ScrollToSearchMatch(left, match);
    }

    private void ScrollToSearchMatch(bool left, SearchMatch match)
    {
        EnsureRowVisible(match.Row);
        ListBox list = GetList(left);
        var scroll = FindScrollViewer(list);
        if (scroll == null)
        {
            return;
        }

        list.UpdateLayout();
        RefreshVisibleHighlights(left);
        HighlightTextBlock? block = FindRowBlock(list, match.Row);
        string? line = GetLineText(match.Row, left);
        if (block == null || line == null)
        {
            return;
        }

        int start = Math.Clamp(match.Span.Start, 0, line.Length);
        int end = Math.Clamp(match.Span.End, 0, line.Length);
        Point origin = block.TranslatePoint(new Point(0, 0), scroll);
        double startX = origin.X + scroll.HorizontalOffset + MeasureTextWidth(block, line.Substring(0, start));
        double endX = origin.X + scroll.HorizontalOffset + MeasureTextWidth(block, line.Substring(0, end));
        double viewLeft = scroll.HorizontalOffset;
        double viewRight = scroll.HorizontalOffset + scroll.ViewportWidth;
        const double margin = 32;
        if (startX < viewLeft + margin || endX > viewRight - margin)
        {
            double target = Math.Clamp(startX - margin, 0, scroll.ScrollableWidth);
            scroll.ScrollToHorizontalOffset(target);
        }
    }

    private void EnsureRowVisible(int row)
    {
        var scroll = FindScrollViewer(LeftList);
        if (scroll == null || RowCount == 0)
        {
            return;
        }

        int clamped = Math.Clamp(row, 0, RowCount - 1);
        double top = clamped * DiffRowHeight;
        double viewTop = scroll.VerticalOffset;
        double viewBottom = viewTop + scroll.ViewportHeight;
        if (top >= viewTop + 4 && top + DiffRowHeight <= viewBottom - 4)
        {
            return;
        }

        double target = Math.Clamp(top - scroll.ViewportHeight * CurrentHunkAnchorRatio, 0, scroll.ScrollableHeight);
        _syncingScroll = true;
        try
        {
            FindScrollViewer(LeftList)?.ScrollToVerticalOffset(target);
            FindScrollViewer(RightList)?.ScrollToVerticalOffset(target);
        }
        finally
        {
            _syncingScroll = false;
        }

        LeftList.UpdateLayout();
        RightList.UpdateLayout();
        RefreshVisibleHighlights(true);
        RefreshVisibleHighlights(false);
        PositionHunkActions();
    }

    private void UpdateSearchCount(bool left)
    {
        var state = GetSearchState(left);
        TextBlock label = left ? LeftSearchCount : RightSearchCount;
        if (state.Matches.Count == 0)
        {
            label.Text = GetSearchBox(left).Text.Length == 0 ? "0 / 0" : "无结果";
            return;
        }

        int current = Math.Clamp(state.CurrentIndex, 0, state.Matches.Count - 1) + 1;
        label.Text = $"{current} / {state.Matches.Count}";
    }

    private void UpdateSearchPlaceholder(bool left)
    {
        TextBlock placeholder = left ? LeftSearchPlaceholder : RightSearchPlaceholder;
        placeholder.Visibility = GetSearchBox(left).Text.Length == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void LeftFind_Click(object sender, RoutedEventArgs e) => OpenSearch(true);

    private void RightFind_Click(object sender, RoutedEventArgs e) => OpenSearch(false);

    private void LeftSearchBox_TextChanged(object sender, TextChangedEventArgs e) => OnSearchTextChanged(true);

    private void RightSearchBox_TextChanged(object sender, TextChangedEventArgs e) => OnSearchTextChanged(false);

    private void OnSearchTextChanged(bool left)
    {
        if (LeftSearchBox == null || RightSearchBox == null)
        {
            return;
        }

        UpdateSearchPlaceholder(left);
        if (GetSearchState(left).IsOpen)
        {
            RunSearch(left, selectCurrent: true);
        }
    }

    private void LeftSearchBox_KeyDown(object sender, KeyEventArgs e) => OnSearchBoxKeyDown(true, e);

    private void RightSearchBox_KeyDown(object sender, KeyEventArgs e) => OnSearchBoxKeyDown(false, e);

    private void OnSearchBoxKeyDown(bool left, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            int delta = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1;
            NavigateSearch(left, delta);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseSearch(left, focusList: true);
        }
    }

    private void LeftSearchPrev_Click(object sender, RoutedEventArgs e) => NavigateSearch(true, -1);

    private void LeftSearchNext_Click(object sender, RoutedEventArgs e) => NavigateSearch(true, 1);

    private void LeftSearchClose_Click(object sender, RoutedEventArgs e) => CloseSearch(true, focusList: true);

    private void RightSearchPrev_Click(object sender, RoutedEventArgs e) => NavigateSearch(false, -1);

    private void RightSearchNext_Click(object sender, RoutedEventArgs e) => NavigateSearch(false, 1);

    private void RightSearchClose_Click(object sender, RoutedEventArgs e) => CloseSearch(false, focusList: true);

    private void RefreshVisibleHighlights(bool left, bool force = false)
    {
        if (RowCount == 0)
        {
            return;
        }

        ListBox list = GetList(left);
        var scroll = FindScrollViewer(list);
        if (scroll == null)
        {
            return;
        }

        var selection = GetSelectionState(left);
        bool hasSelection = selection.HasSelection;
        (int Row, int Offset) start = default;
        (int Row, int Offset) end = default;
        if (hasSelection)
        {
            start = selection.Start;
            end = selection.End;
        }

        var search = GetSearchState(left);
        SearchMatch? currentMatch = search.Current;
        int first = Math.Max(0, (int)Math.Floor(scroll.VerticalOffset / DiffRowHeight) - 1);
        int last = Math.Min(RowCount - 1, (int)Math.Ceiling((scroll.VerticalOffset + scroll.ViewportHeight) / DiffRowHeight) + 1);
        for (int row = first; row <= last; row++)
        {
            if (list.ItemContainerGenerator.ContainerFromIndex(row) is not ListBoxItem container)
            {
                continue;
            }

            HighlightTextBlock? block = FindVisualChild<HighlightTextBlock>(container);
            if (block == null)
            {
                continue;
            }

            int selectionStart = -1;
            int selectionEnd = -1;
            if (hasSelection && row >= start.Row && row <= end.Row)
            {
                string? line = GetLineText(row, left);
                if (!string.IsNullOrEmpty(line))
                {
                    selectionStart = row == start.Row ? Math.Clamp(start.Offset, 0, line.Length) : 0;
                    selectionEnd = row == end.Row ? Math.Clamp(end.Offset, 0, line.Length) : line.Length;
                    if (selectionEnd <= selectionStart)
                    {
                        selectionStart = -1;
                        selectionEnd = -1;
                    }
                }
            }

            search.ByRow.TryGetValue(row, out List<TextSpan>? spans);
            TextSpan? current = currentMatch is { } match && match.Row == row ? match.Span : null;
            block.ApplyHighlights(selectionStart, selectionEnd, spans, current, force);
        }
    }

    private void QueueVisibleHighlightRefresh()
    {
        if (_highlightRefreshQueued || !HasActiveTextHighlights)
        {
            return;
        }

        _highlightRefreshQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
        {
            _highlightRefreshQueued = false;
            if (!HasActiveTextHighlights)
            {
                return;
            }

            RefreshVisibleHighlights(true);
            RefreshVisibleHighlights(false);
        }));
    }

    private void ItemContainerGenerator_StatusChanged(object? sender, EventArgs e)
    {
        if (!HasActiveTextHighlights || sender is not ItemContainerGenerator generator)
        {
            return;
        }

        if (generator.Status == GeneratorStatus.ContainersGenerated)
        {
            QueueVisibleHighlightRefresh();
        }
    }

    private void DiffList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBox list || e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        if (e.OriginalSource is DependencyObject source && IsInsideScrollBar(source))
        {
            return;
        }

        Point point = e.GetPosition(list);
        int row = RowFromPoint(list, point);
        if (row < 0)
        {
            return;
        }

        bool left = ReferenceEquals(list, LeftList);
        _activeSideIsLeft = left;
        list.Focus();
        if (list.SelectedIndex != row)
        {
            list.SelectedIndex = row;
        }

        e.Handled = true;
        var hit = HitTestText(list, left, point, row);
        if (hit.Row < 0)
        {
            return;
        }

        int clickCount = e.ClickCount;
        if (clickCount >= 3)
        {
            CancelSelectionDrag();
            string? line = GetLineText(hit.Row, left);
            SetSelection(left, hit.Row, 0, hit.Row, line?.Length ?? 0, clearOther: true);
            return;
        }

        if (clickCount == 2)
        {
            CancelSelectionDrag();
            string? line = GetLineText(hit.Row, left);
            if (!string.IsNullOrEmpty(line))
            {
                int probe = Math.Min(hit.Offset, line.Length - 1);
                var range = TextSelectionHelper.FindWordRange(line, probe);
                SetSelection(left, hit.Row, range.Start, hit.Row, range.Start + range.Length, clearOther: true);
            }

            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 && GetSelectionState(left).AnchorRow >= 0)
        {
            SetSelectionFocus(left, hit.Row, hit.Offset);
        }
        else
        {
            SetSelection(left, hit.Row, hit.Offset, hit.Row, hit.Offset, clearOther: true);
        }

        _selectionDragLeft = left;
        _selectionDragStart = point;
        _selectionDragMoved = false;
        _selectionDragging = true;
        list.CaptureMouse();
    }

    private void DiffList_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_selectionDragging || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        if (sender is not ListBox list)
        {
            return;
        }

        bool left = ReferenceEquals(list, LeftList);
        if (left != _selectionDragLeft)
        {
            return;
        }

        Point point = e.GetPosition(list);
        if (!_selectionDragMoved)
        {
            if (Math.Abs(point.X - _selectionDragStart.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(point.Y - _selectionDragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            {
                return;
            }

            _selectionDragMoved = true;
            list.CaptureMouse();
        }

        var hit = HitTestDragPoint(list, left, point);
        if (hit.Row < 0)
        {
            return;
        }

        var selection = GetSelectionState(left);
        if (selection.FocusRow != hit.Row || selection.FocusOffset != hit.Offset)
        {
            selection.FocusRow = hit.Row;
            selection.FocusOffset = hit.Offset;
            RefreshVisibleHighlights(left);
        }

        e.Handled = true;
    }

    private void DiffList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_selectionDragging || sender is not ListBox list)
        {
            return;
        }

        bool left = ReferenceEquals(list, LeftList);
        if (left != _selectionDragLeft)
        {
            return;
        }

        bool wasDrag = _selectionDragMoved;
        _selectionDragging = false;
        _selectionDragMoved = false;
        if (list.IsMouseCaptured)
        {
            list.ReleaseMouseCapture();
        }

        if (wasDrag)
        {
            e.Handled = true;
        }
    }

    private void DiffList_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (sender is ListBox list
            && _selectionDragging
            && ReferenceEquals(list, _selectionDragLeft ? LeftList : RightList))
        {
            _selectionDragging = false;
            _selectionDragMoved = false;
        }
    }

    private void CancelSelectionDrag()
    {
        ListBox list = _selectionDragLeft ? LeftList : RightList;
        _selectionDragging = false;
        _selectionDragMoved = false;
        if (list.IsMouseCaptured)
        {
            list.ReleaseMouseCapture();
        }
    }

    private void ClearSelection(bool left, bool refresh = true)
    {
        var selection = GetSelectionState(left);
        if (selection.AnchorRow < 0 && selection.FocusRow < 0)
        {
            return;
        }

        selection.Clear();
        if (_selectionDragging && _selectionDragLeft == left)
        {
            CancelSelectionDrag();
        }

        if (refresh)
        {
            RefreshVisibleHighlights(left);
        }
    }

    private void SetSelection(bool left, int anchorRow, int anchorOffset, int focusRow, int focusOffset, bool clearOther)
    {
        if (clearOther)
        {
            ClearSelection(!left, refresh: true);
        }

        var selection = GetSelectionState(left);
        var (aRow, aOffset) = NormalizePoint(left, anchorRow, anchorOffset);
        var (fRow, fOffset) = NormalizePoint(left, focusRow, focusOffset);
        selection.AnchorRow = aRow;
        selection.AnchorOffset = aOffset;
        selection.FocusRow = fRow;
        selection.FocusOffset = fOffset;
        RefreshVisibleHighlights(left);
    }

    private void SetSelectionFocus(bool left, int row, int offset)
    {
        var selection = GetSelectionState(left);
        if (selection.AnchorRow < 0)
        {
            SetSelection(left, row, offset, row, offset, clearOther: true);
            return;
        }

        ClearSelection(!left, refresh: true);
        var (targetRow, targetOffset) = NormalizePoint(left, row, offset);
        selection.FocusRow = targetRow;
        selection.FocusOffset = targetOffset;
        RefreshVisibleHighlights(left);
    }

    private (int Row, int Offset) NormalizePoint(bool left, int row, int offset)
    {
        if (RowCount == 0)
        {
            return (-1, 0);
        }

        row = Math.Clamp(row, 0, RowCount - 1);
        string? line = GetLineText(row, left);
        offset = line == null ? 0 : Math.Clamp(offset, 0, line.Length);
        return (row, offset);
    }

    private int NormalizeOffset(bool left, int row, int offset)
    {
        string? line = GetLineText(row, left);
        return line == null ? 0 : Math.Clamp(offset, 0, line.Length);
    }

    private void SelectAllInPane(bool left)
    {
        if (RowCount == 0)
        {
            return;
        }

        int last = RowCount - 1;
        string? line = GetLineText(last, left);
        SetSelection(left, 0, 0, last, line?.Length ?? 0, clearOther: true);
    }

    private bool CopySelection(bool left)
    {
        var selection = GetSelectionState(left);
        if (!selection.HasSelection)
        {
            return false;
        }

        var (startRow, startOffset) = selection.Start;
        var (endRow, endOffset) = selection.End;
        string text = TextSelectionHelper.BuildSelectionText(
            RowCount,
            row => GetLineText(row, left),
            startRow,
            startOffset,
            endRow,
            endOffset);
        if (text.Length == 0)
        {
            return false;
        }

        try
        {
            Clipboard.SetText(text);
            SetStatus("已复制所选文字", StatusTone.Success);
        }
        catch (Exception ex)
        {
            SetStatus("复制失败：" + ex.Message, StatusTone.Error);
        }

        return true;
    }

    private bool HandleTextShortcut(KeyEventArgs e)
    {
        ModifierKeys modifiers = Keyboard.Modifiers;
        if (modifiers == ModifierKeys.Control && e.Key == Key.F)
        {
            UpdateActiveSideFromFocus();
            OpenSearch(_activeSideIsLeft);
            e.Handled = true;
            return true;
        }

        if (modifiers == ModifierKeys.Control && e.Key == Key.A)
        {
            if (Keyboard.FocusedElement is TextBoxBase)
            {
                return false;
            }

            UpdateActiveSideFromFocus();
            SelectAllInPane(_activeSideIsLeft);
            e.Handled = true;
            return true;
        }

        if (modifiers == ModifierKeys.Control && e.Key == Key.C)
        {
            if (Keyboard.FocusedElement is TextBoxBase)
            {
                return false;
            }

            UpdateActiveSideFromFocus();
            bool left = _activeSideIsLeft;
            if (!GetSelectionState(left).HasSelection && GetSelectionState(!left).HasSelection)
            {
                left = !left;
            }

            if (CopySelection(left))
            {
                e.Handled = true;
                return true;
            }

            return false;
        }

        if (e.Key == Key.F3)
        {
            UpdateActiveSideFromFocus();
            bool left = _activeSideIsLeft;
            if (GetSearchState(left).Matches.Count == 0)
            {
                if (GetSearchState(!left).Matches.Count > 0)
                {
                    left = !left;
                }
                else
                {
                    return false;
                }
            }

            int delta = (modifiers & ModifierKeys.Shift) != 0 ? -1 : 1;
            NavigateSearch(left, delta);
            e.Handled = true;
            return true;
        }

        return false;
    }

    private void UpdateActiveSideFromFocus()
    {
        if (Keyboard.FocusedElement is DependencyObject focused)
        {
            if (IsDescendantOf(focused, RightPane))
            {
                _activeSideIsLeft = false;
            }
            else if (IsDescendantOf(focused, LeftPane))
            {
                _activeSideIsLeft = true;
            }
        }
    }

    private static bool IsDescendantOf(DependencyObject? node, DependencyObject ancestor)
    {
        while (node != null)
        {
            if (ReferenceEquals(node, ancestor))
            {
                return true;
            }

            node = node is Visual or Visual3D
                ? VisualTreeHelper.GetParent(node)
                : LogicalTreeHelper.GetParent(node);
        }

        return false;
    }

    private bool TryShowTextContextMenu(ListBox list, bool left, MouseButtonEventArgs e)
    {
        var selection = GetSelectionState(left);
        if (!selection.HasSelection)
        {
            return false;
        }

        Point point = e.GetPosition(list);
        int row = RowFromPoint(list, point);
        if (row < 0)
        {
            return false;
        }

        var hit = HitTestText(list, left, point, row);
        if (hit.Row < 0)
        {
            return false;
        }

        var (startRow, startOffset) = selection.Start;
        var (endRow, endOffset) = selection.End;
        bool afterStart = hit.Row > startRow || (hit.Row == startRow && hit.Offset >= startOffset);
        bool beforeEnd = hit.Row < endRow || (hit.Row == endRow && hit.Offset <= endOffset);
        if (!afterStart || !beforeEnd)
        {
            return false;
        }

        _activeSideIsLeft = left;
        var menu = new ContextMenu { PlacementTarget = list, Placement = PlacementMode.MousePoint };
        var copy = new MenuItem { Header = "复制", InputGestureText = "Ctrl+C" };
        copy.Click += (_, _) => CopySelection(left);
        var selectAll = new MenuItem { Header = "全选", InputGestureText = "Ctrl+A" };
        selectAll.Click += (_, _) => SelectAllInPane(left);
        var find = new MenuItem { Header = "查找…", InputGestureText = "Ctrl+F" };
        find.Click += (_, _) => OpenSearch(left);
        menu.Items.Add(copy);
        menu.Items.Add(selectAll);
        menu.Items.Add(find);
        menu.IsOpen = true;
        return true;
    }

    private (int Row, int Offset) HitTestText(ListBox list, bool left, Point pointInList, int row)
    {
        if (row < 0 || row >= RowCount)
        {
            return (-1, 0);
        }

        string? line = GetLineText(row, left);
        if (line == null)
        {
            return (row, 0);
        }

        HighlightTextBlock? block = FindRowBlock(list, row);
        if (block == null)
        {
            return (row, 0);
        }

        Point inBlock = list.TranslatePoint(pointInList, block);
        return (row, NormalizeOffset(left, row, OffsetFromX(block, line, inBlock.X)));
    }

    private (int Row, int Offset) HitTestDragPoint(ListBox list, bool left, Point pointInList)
    {
        if (RowCount == 0)
        {
            return (-1, 0);
        }

        int row = RowFromPoint(list, pointInList);
        if (row >= 0)
        {
            return HitTestText(list, left, pointInList, row);
        }

        var scroll = FindScrollViewer(list);
        if (scroll == null)
        {
            return (-1, 0);
        }

        Point inScroll = list.TranslatePoint(pointInList, scroll);
        double contentY = inScroll.Y + scroll.VerticalOffset;
        double totalHeight = RowCount * DiffRowHeight;
        if (contentY <= 0)
        {
            return (0, 0);
        }

        if (contentY >= totalHeight)
        {
            int last = RowCount - 1;
            return (last, GetLineText(last, left)?.Length ?? 0);
        }

        row = Math.Clamp((int)Math.Floor(contentY / DiffRowHeight), 0, RowCount - 1);
        string? line = GetLineText(row, left);
        if (line == null)
        {
            return (row, 0);
        }

        HighlightTextBlock? block = FindRowBlock(list, row);
        if (block != null)
        {
            Point inBlock = list.TranslatePoint(pointInList, block);
            return (row, NormalizeOffset(left, row, OffsetFromX(block, line, inBlock.X)));
        }

        double textStart = _vm.IsHexMode ? 97 : 63;
        double localX = inScroll.X + scroll.HorizontalOffset - textStart;
        return (row, NormalizeOffset(left, row, OffsetFromX(null, line, localX)));
    }

    private static int RowFromPoint(ListBox list, Point point)
    {
        DependencyObject? current = list.InputHitTest(point) as DependencyObject;
        while (current != null)
        {
            if (current is ListBoxItem item)
            {
                return list.ItemContainerGenerator.IndexFromContainer(item);
            }

            if (current is ListBox)
            {
                break;
            }

            current = current is Visual or Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return -1;
    }

    private static bool IsInsideScrollBar(DependencyObject source)
    {
        DependencyObject? current = source;
        while (current != null)
        {
            if (current is ScrollBar)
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

    private static HighlightTextBlock? FindRowBlock(ListBox list, int row)
    {
        if (row < 0 || row >= list.Items.Count)
        {
            return null;
        }

        if (list.ItemContainerGenerator.ContainerFromIndex(row) is not ListBoxItem container)
        {
            return null;
        }

        return FindVisualChild<HighlightTextBlock>(container);
    }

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

    private int OffsetFromX(HighlightTextBlock? reference, string text, double localX)
    {
        if (text.Length == 0 || localX <= 0)
        {
            return 0;
        }

        double fullWidth = MeasureTextWidth(reference, text);
        if (localX >= fullWidth)
        {
            return text.Length;
        }

        int low = 0;
        int high = text.Length;
        while (low < high)
        {
            int mid = (low + high + 1) / 2;
            double width = MeasureTextWidth(reference, text.Substring(0, mid));
            if (width <= localX)
            {
                low = mid;
            }
            else
            {
                high = mid - 1;
            }
        }

        if (low < text.Length)
        {
            double left = low == 0 ? 0 : MeasureTextWidth(reference, text.Substring(0, low));
            double right = MeasureTextWidth(reference, text.Substring(0, low + 1));
            if (localX > left + (right - left) * 0.5)
            {
                return low + 1;
            }
        }

        return low;
    }

    private double MeasureTextWidth(HighlightTextBlock? reference, string text)
    {
        if (text.Length == 0)
        {
            return 0;
        }

        FontFamily family = reference?.FontFamily
            ?? TryFindResource("MonoFont") as FontFamily
            ?? new FontFamily("Consolas");
        double fontSize = reference?.FontSize ?? (_vm.IsHexMode ? 12.5 : 13);
        FontStyle style = reference?.FontStyle ?? FontStyles.Normal;
        FontWeight weight = reference?.FontWeight ?? FontWeights.Normal;
        FontStretch stretch = reference?.FontStretch ?? FontStretches.Normal;
        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface(family, style, weight, stretch),
            fontSize,
            Brushes.Black,
            pixelsPerDip);
        return formatted.WidthIncludingTrailingWhitespace;
    }
}
