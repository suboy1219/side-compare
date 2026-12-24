using System.Globalization;
using System.IO;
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
    private readonly DispatcherTimer _rediffTimer;
    private string?[] _leftLineTexts = Array.Empty<string?>();
    private string?[] _rightLineTexts = Array.Empty<string?>();
    private DiffSideLayout? _leftLayout;
    private DiffSideLayout? _rightLayout;
    private int[] _leftToRightLine = Array.Empty<int>();
    private int[] _rightToLeftLine = Array.Empty<int>();
    private string _leftSavedText = string.Empty;
    private string _rightSavedText = string.Empty;
    private bool _leftDirty;
    private bool _rightDirty;
    private bool _activeSideIsLeft = true;
    private bool _selectionDragging;
    private bool _selectionDragLeft;
    private bool _selectionDragMoved;
    private Point _selectionDragStart;
    private bool _pendingSearchRefresh;
    private bool _highlightRefreshQueued;
    private bool _suppressEditorEvents;
    private bool _syncingEditorScroll;
    private int _editVersion;

    private bool HasActiveTextHighlights => _leftSelection.HasSelection
        || _rightSelection.HasSelection
        || (_leftSearch.IsOpen && LeftSearchBox.Text.Length > 0)
        || (_rightSearch.IsOpen && RightSearchBox.Text.Length > 0);

    private ListBox GetList(bool left) => left ? LeftList : RightList;

    private DiffEditor GetEditor(bool left) => left ? LeftEditor : RightEditor;

    private TextBox GetSearchBox(bool left) => left ? LeftSearchBox : RightSearchBox;

    private PaneSearchState GetSearchState(bool left) => left ? _leftSearch : _rightSearch;

    private TextSelectionState GetSelectionState(bool left) => left ? _leftSelection : _rightSelection;

    private void FocusSide(bool left)
    {
        if (_vm.IsHexMode)
        {
            GetList(left).Focus();
        }
        else
        {
            GetEditor(left).FocusInput();
        }
    }

    private string? GetLineText(int row, bool left)
    {
        if (!_vm.IsHexMode)
        {
            string[] fileLines = GetEditor(left).GetFileLines();
            return row >= 0 && row < fileLines.Length ? fileLines[row] : null;
        }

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
        LeftEditor.ClearSearchHighlights();
        RightEditor.ClearSearchHighlights();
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
        if (_hexDiff == null)
        {
            _leftLineTexts = Array.Empty<string?>();
            _rightLineTexts = Array.Empty<string?>();
            return;
        }

        int count = Math.Min(rows.Count, _hexDiff.Rows.Count);
        _leftLineTexts = new string?[count];
        _rightLineTexts = new string?[count];
        for (int i = 0; i < count; i++)
        {
            var row = _hexDiff.Rows[i];
            _leftLineTexts[i] = row.Left == null ? null : HexTextBuilder.GetDisplayText(row.Left);
            _rightLineTexts[i] = row.Right == null ? null : HexTextBuilder.GetDisplayText(row.Right);
        }
    }

    private void SchedulePostResetRefresh()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (_vm.IsHexMode)
            {
                LeftList.UpdateLayout();
                RightList.UpdateLayout();
                RefreshVisibleHighlights(true);
                RefreshVisibleHighlights(false);
            }

            PositionHunkActions();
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

    private void RefreshSearchAfterTextEdit()
    {
        if (_vm.IsHexMode)
        {
            return;
        }

        if (_leftSearch.IsOpen && LeftSearchBox.Text.Length > 0)
        {
            RunSearch(true, selectCurrent: false);
        }

        if (_rightSearch.IsOpen && RightSearchBox.Text.Length > 0)
        {
            RunSearch(false, selectCurrent: false);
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
            ApplySearchVisuals(left, selectCurrent: false);
        }
    }

    private void CloseSearch(bool left, bool focusList)
    {
        var state = GetSearchState(left);
        if (!state.IsOpen)
        {
            if (focusList)
            {
                FocusSide(left);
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
        if (_vm.IsHexMode)
        {
            RefreshVisibleHighlights(left);
        }
        else
        {
            GetEditor(left).ClearSearchHighlights();
        }

        if (focusList)
        {
            FocusSide(left);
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
        if (query.Length > 0)
        {
            if (_vm.IsHexMode)
            {
                string?[] lines = left ? _leftLineTexts : _rightLineTexts;
                for (int row = 0; row < RowCount; row++)
                {
                    string? line = row < lines.Length ? lines[row] : null;
                    CollectMatches(row, line);
                }
            }
            else
            {
                string[] lines = GetEditor(left).GetFileLines();
                for (int row = 0; row < lines.Length; row++)
                {
                    CollectMatches(row, lines[row]);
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
        ApplySearchVisuals(left, selectCurrent);

        void CollectMatches(int row, string? line)
        {
            if (string.IsNullOrEmpty(line))
            {
                return;
            }

            var spans = TextMatchFinder.FindAll(line, query);
            if (spans.Count == 0)
            {
                return;
            }

            state.ByRow[row] = spans;
            foreach (var span in spans)
            {
                state.Matches.Add(new SearchMatch(row, span));
            }
        }
    }

    private int GetSearchStartRow(bool left)
    {
        if (!_vm.IsHexMode)
        {
            return GetEditor(left).GetAnchorLine(CurrentHunkAnchorRatio);
        }

        var scroll = FindScrollViewer(GetList(left));
        if (scroll != null && RowCount > 0)
        {
            double anchor = scroll.VerticalOffset + scroll.ViewportHeight * CurrentHunkAnchorRatio;
            return Math.Clamp((int)Math.Floor(anchor / DiffRowHeight), 0, RowCount - 1);
        }

        return 0;
    }

    private void ApplySearchVisuals(bool left, bool selectCurrent)
    {
        var state = GetSearchState(left);
        if (_vm.IsHexMode)
        {
            RefreshVisibleHighlights(left);
        }
        else
        {
            SearchMatch? current = state.Current;
            GetEditor(left).SetSearchHighlights(
                state.ByRow,
                current is { } match ? (match.Row, match.Span) : null);
        }

        if (selectCurrent && state.Current is { } selected)
        {
            SelectCurrentSearchMatch(left, selected);
        }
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
        ApplySearchVisuals(left, selectCurrent: true);
    }

    private void SelectCurrentSearchMatch(bool left, SearchMatch match)
    {
        _activeSideIsLeft = left;
        if (_vm.IsHexMode)
        {
            SetSelection(left, match.Row, match.Span.Start, match.Row, match.Span.End, clearOther: true);
            UpdateSearchCount(left);
            ScrollToSearchMatch(left, match);
            return;
        }

        GetEditor(left).SelectTextRange(match.Row, match.Span.Start, match.Span.Length);
        UpdateSearchCount(left);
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
        if (!_vm.IsHexMode)
        {
            return;
        }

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
        if (!_vm.IsHexMode || RowCount == 0)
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
        if (!_vm.IsHexMode || _highlightRefreshQueued || !HasActiveTextHighlights)
        {
            return;
        }

        _highlightRefreshQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
        {
            _highlightRefreshQueued = false;
            if (!_vm.IsHexMode || !HasActiveTextHighlights)
            {
                return;
            }

            RefreshVisibleHighlights(true);
            RefreshVisibleHighlights(false);
        }));
    }

    private void ItemContainerGenerator_StatusChanged(object? sender, EventArgs e)
    {
        if (!_vm.IsHexMode || !HasActiveTextHighlights || sender is not ItemContainerGenerator generator)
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
        if (!_vm.IsHexMode || sender is not ListBox list || e.ChangedButton != MouseButton.Left)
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
        if (!_vm.IsHexMode)
        {
            DiffEditor editor = GetEditor(left);
            editor.FocusInput();
            editor.SelectAll();
            return;
        }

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
        if (!_vm.IsHexMode)
        {
            DiffEditor editor = GetEditor(left);
            if (!editor.HasSelection)
            {
                return false;
            }

            editor.CopySelection();
            SetStatus("已复制所选文字", StatusTone.Success);
            return true;
        }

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
            if (!_vm.IsHexMode)
            {
                if (!GetEditor(left).HasSelection && GetEditor(!left).HasSelection)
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
        if (!_vm.IsHexMode)
        {
            return false;
        }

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

    private void OnEditorDocumentChanged(bool left)
    {
        if (_suppressEditorEvents || _vm.IsHexMode || GetEditor(left).IsReadOnly)
        {
            return;
        }

        _editVersion++;
        UpdateDirtyState(left);
        UpdateLiveMeta();
        string label = left ? "左侧" : "右侧";
        if (!CanRecompareEditedText())
        {
            bool dirty = left ? _leftDirty : _rightDirty;
            SetStatus(
                dirty ? $"{label}已修改 · 未保存" : "没有未保存的修改",
                dirty ? StatusTone.Warning : StatusTone.Neutral);
            return;
        }

        SetStatus($"{label}已修改 · 正在重新比较…", StatusTone.Warning);
        _rediffTimer.Stop();
        _rediffTimer.Start();
    }

    private void RediffTimer_Tick(object? sender, EventArgs e)
    {
        _rediffTimer.Stop();
        if (!_vm.IsHexMode)
        {
            _ = RecompareEditedTextAsync();
        }
    }

    private void OnEditorViewChanged(bool sourceLeft)
    {
        if (_suppressEditorEvents || _vm.IsHexMode || _syncingEditorScroll)
        {
            return;
        }

        _syncingEditorScroll = true;
        try
        {
            SyncEditorScroll(sourceLeft);
            UpdateCurrentHunkFromEditorScroll(sourceLeft);
        }
        finally
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => _syncingEditorScroll = false));
        }
    }

    private void SyncEditorScroll(bool sourceLeft)
    {
        int[] map = sourceLeft ? _leftToRightLine : _rightToLeftLine;
        if (map.Length == 0)
        {
            return;
        }

        DiffEditor source = GetEditor(sourceLeft);
        DiffEditor target = GetEditor(!sourceLeft);
        var (line, fraction) = source.GetTopVisibleLineAndFraction();
        int clampedLine = Math.Clamp(line, 0, map.Length - 1);
        int targetLine = Math.Clamp(map[clampedLine], 0, Math.Max(0, target.DisplayLineCount - 1));
        target.ScrollToLineFraction(targetLine, fraction);
    }

    private void UpdateCurrentHunkFromEditorScroll(bool sourceLeft)
    {
        if (_vm.IsHexMode || HunkCount == 0)
        {
            return;
        }

        DiffSideLayout? layout = sourceLeft ? _leftLayout : _rightLayout;
        DiffEditor editor = GetEditor(sourceLeft);
        if (layout == null || layout.LineCount == 0)
        {
            PositionHunkActions();
            return;
        }

        int anchor = editor.GetAnchorLine(CurrentHunkAnchorRatio);
        int hunk = FindNearestHunk(layout, anchor);
        if (hunk >= 0 && hunk != _currentHunk && hunk < HunkCount)
        {
            _currentHunk = hunk;
            _vm.HunkText = $"{hunk + 1} / {HunkCount}";
        }

        PositionHunkActions();
    }

    private static int FindNearestHunk(DiffSideLayout layout, int line)
    {
        if (layout.LineCount <= 0)
        {
            return layout.HunkRanges.Length > 0 ? 0 : -1;
        }

        int clamped = Math.Clamp(line, 0, layout.LineCount - 1);
        int direct = layout.HunkForLine[clamped];
        if (direct >= 0)
        {
            return direct;
        }

        int best = -1;
        int bestDistance = int.MaxValue;
        for (int i = 0; i < layout.HunkRanges.Length; i++)
        {
            DiffHunkLineRange range = layout.HunkRanges[i];
            if (!range.HasLine)
            {
                continue;
            }

            int distance = clamped < range.Start
                ? range.Start - clamped
                : clamped >= range.End ? clamped - (range.End - 1) : 0;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }

        return best;
    }

    private void ApplyTextDiffPresentation(DiffResult diff, bool resetNavigation)
    {
        _leftLayout = DiffLayoutBuilder.Build(diff, true, LeftEditor.FileLineCount);
        _rightLayout = DiffLayoutBuilder.Build(diff, false, RightEditor.FileLineCount);
        LeftEditor.SetLayout(_leftLayout);
        RightEditor.SetLayout(_rightLayout);
        BuildEditorLineMaps(diff, LeftEditor.FileLineCount, RightEditor.FileLineCount);
        _vm.Rows = Array.Empty<object>();
        _vm.HasDiff = diff.HunkCount > 0;
        if (resetNavigation)
        {
            _currentHunk = diff.HunkCount > 0 ? 0 : -1;
        }
        else if (diff.HunkCount == 0)
        {
            _currentHunk = -1;
        }
        else if (_currentHunk < 0 || _currentHunk >= diff.HunkCount)
        {
            _currentHunk = 0;
        }

        BuildDiffMarkers();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(PositionHunkActions));
    }

    private void BuildEditorLineMaps(DiffResult diff, int leftCount, int rightCount)
    {
        int rowCount = diff.Rows.Count;
        var rowLeft = new int[rowCount];
        var rowRight = new int[rowCount];
        Array.Fill(rowLeft, -1);
        Array.Fill(rowRight, -1);
        for (int i = 0; i < rowCount; i++)
        {
            DiffRow row = diff.Rows[i];
            if (row.Left != null && leftCount > 0)
            {
                int line = row.Left.Number - 1;
                if (line >= 0 && line < leftCount)
                {
                    rowLeft[i] = line;
                }
            }

            if (row.Right != null && rightCount > 0)
            {
                int line = row.Right.Number - 1;
                if (line >= 0 && line < rightCount)
                {
                    rowRight[i] = line;
                }
            }
        }

        _leftToRightLine = BuildLineMap(rowLeft, rowRight, leftCount, rightCount);
        _rightToLeftLine = BuildLineMap(rowRight, rowLeft, rightCount, leftCount);

        static int[] BuildLineMap(int[] sourceRows, int[] targetRows, int sourceCount, int targetCount)
        {
            if (sourceCount <= 0 || targetCount <= 0)
            {
                return Array.Empty<int>();
            }

            int count = sourceRows.Length;
            var nextTarget = new int[count];
            var previousTarget = new int[count];
            Array.Fill(nextTarget, -1);
            Array.Fill(previousTarget, -1);
            int next = -1;
            for (int i = count - 1; i >= 0; i--)
            {
                if (targetRows[i] >= 0)
                {
                    next = targetRows[i];
                }

                nextTarget[i] = next;
            }

            int previous = -1;
            for (int i = 0; i < count; i++)
            {
                if (targetRows[i] >= 0)
                {
                    previous = targetRows[i];
                }

                previousTarget[i] = previous;
            }

            var map = new int[sourceCount];
            for (int i = 0; i < count; i++)
            {
                int sourceLine = sourceRows[i];
                if (sourceLine < 0)
                {
                    continue;
                }

                int target = targetRows[i] >= 0
                    ? targetRows[i]
                    : nextTarget[i] >= 0
                        ? nextTarget[i]
                        : previousTarget[i] >= 0 ? previousTarget[i] : 0;
                map[sourceLine] = Math.Clamp(target, 0, targetCount - 1);
            }

            return map;
        }
    }

    private async Task RecompareEditedTextAsync()
    {
        if (!CanRecompareEditedText())
        {
            return;
        }

        _rediffTimer.Stop();
        string leftText = LeftEditor.Text;
        string rightText = RightEditor.Text;
        int version = _editVersion;
        var options = new DiffOptions
        {
            IgnoreWhitespace = _vm.IgnoreWhitespace,
            IgnoreCase = _vm.IgnoreCase
        };

        _cts?.Cancel();
        _cts?.Dispose();
        var cts = new CancellationTokenSource();
        _cts = cts;
        _vm.IsBusy = true;
        string? error = null;
        try
        {
            DiffResult diff = await Task.Run(() =>
            {
                string[] leftLines = TextFileLines.Split(leftText);
                string[] rightLines = TextFileLines.Split(rightText);
                return LineDiffer.Build(leftLines, rightLines, options, cts.Token);
            }, cts.Token);
            if (cts.IsCancellationRequested)
            {
                return;
            }

            if (version != _editVersion)
            {
                _rediffTimer.Stop();
                _rediffTimer.Start();
                return;
            }

            ApplyEditedDiff(diff);
            RefreshSearchAfterTextEdit();
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                UpdateCurrentHunkFromEditorScroll(_activeSideIsLeft);
                BuildDiffMarkers();
                PositionHunkActions();
            }));
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            error = "重新比较失败：" + ex.Message;
        }
        finally
        {
            if (ReferenceEquals(_cts, cts))
            {
                _vm.IsBusy = false;
            }
        }

        if (error != null)
        {
            SetStatus(error, StatusTone.Error);
        }
    }

    private bool CanRecompareEditedText() =>
        !_vm.IsHexMode
        && _leftFile != null
        && _rightFile != null
        && _leftFile.Error == null
        && _rightFile.Error == null
        && _leftFile.Path.Length > 0
        && _rightFile.Path.Length > 0
        && !LeftEditor.IsReadOnly
        && !RightEditor.IsReadOnly;

    private void ApplyEditedDiff(DiffResult diff)
    {
        _diff = diff;
        ApplyTextDiffPresentation(diff, resetNavigation: false);
        UpdateLiveMeta();
        if (diff.HunkCount == 0)
        {
            _currentHunk = -1;
            _vm.HunkText = string.Empty;
            HunkActions.Visibility = Visibility.Collapsed;
            string message = _leftDirty || _rightDirty
                ? "两个文件内容一致 · 修改尚未保存"
                : "两个文件内容完全一致";
            SetStatus(message, _leftDirty || _rightDirty ? StatusTone.Warning : StatusTone.Success);
            return;
        }

        string suffix = _leftDirty || _rightDirty ? " · 尚未保存" : string.Empty;
        _vm.HunkText = $"{_currentHunk + 1} / {diff.HunkCount}";
        SetStatus($"{diff.HunkCount} 处差异 · {diff.ChangedLineCount} 行不同{suffix}", StatusTone.Warning);
    }

    private void UpdateDirtyState(bool left)
    {
        string saved = left ? _leftSavedText : _rightSavedText;
        bool dirty = !TextFileLines.NormalizedEquals(GetEditor(left).Text, saved);
        if (left)
        {
            _leftDirty = dirty;
        }
        else
        {
            _rightDirty = dirty;
        }

        UpdateDirtyPresentation();
    }

    private void SetDirty(bool left, bool dirty)
    {
        if (left)
        {
            _leftDirty = dirty;
        }
        else
        {
            _rightDirty = dirty;
        }

        UpdateDirtyPresentation();
    }

    private void UpdateDirtyPresentation()
    {
        _vm.LeftDirty = _leftDirty;
        _vm.RightDirty = _rightDirty;
        _vm.LeftTitle = BuildSideTitle(_leftFile, _leftDirty, "未选择文件");
        _vm.RightTitle = BuildSideTitle(_rightFile, _rightDirty, "未选择文件");
        Title = _leftDirty || _rightDirty
            ? "SideCompare — 文件对比 *"
            : "SideCompare — 文件对比";
    }

    private static string BuildSideTitle(FileContent? file, bool dirty, string fallback)
    {
        string name = file != null && file.Path.Length > 0 ? file.FileName : fallback;
        return dirty ? name + " *" : name;
    }

    private void UpdateLiveMeta()
    {
        if (_vm.IsHexMode)
        {
            return;
        }

        if (_leftFile != null && _leftFile.Error == null && _leftFile.Path.Length > 0)
        {
            _vm.LeftMeta = BuildEditorMeta(_leftFile, LeftEditor, _leftDirty);
        }

        if (_rightFile != null && _rightFile.Error == null && _rightFile.Path.Length > 0)
        {
            _vm.RightMeta = BuildEditorMeta(_rightFile, RightEditor, _rightDirty);
        }
    }

    private static string BuildEditorMeta(FileContent file, DiffEditor editor, bool dirty) =>
        $"{file.EncodingName} · {file.NewlineName} · {editor.FileLineCount:N0} 行 · {(dirty ? "未保存" : file.SizeText)}";

    private async void SaveLeft_Click(object sender, RoutedEventArgs e) => await SaveSideAsync(true);

    private async void SaveRight_Click(object sender, RoutedEventArgs e) => await SaveSideAsync(false);

    private async Task SaveActiveSideAsync()
    {
        UpdateActiveSideFromFocus();
        bool left = _activeSideIsLeft;
        if (!_leftDirty && !_rightDirty)
        {
            SetStatus("没有未保存的修改", StatusTone.Neutral);
            return;
        }

        if (!(left ? _leftDirty : _rightDirty) && (!left ? _leftDirty : _rightDirty))
        {
            left = !left;
        }

        if (left ? _leftDirty : _rightDirty)
        {
            await SaveSideAsync(left);
        }
    }

    private async Task<bool> SaveSideAsync(bool left)
    {
        if (!(left ? _leftDirty : _rightDirty))
        {
            return true;
        }

        if (!SaveSideCore(left))
        {
            return false;
        }

        await RecompareEditedTextAsync();
        UpdateLiveMeta();
        string label = left ? "左侧" : "右侧";
        FileContent? file = left ? _leftFile : _rightFile;
        SetStatus(file == null ? $"已保存{label}文件" : $"已保存{label}文件：{file.Path}", StatusTone.Success);
        return true;
    }

    private bool SaveSideCore(bool left)
    {
        if (_vm.IsHexMode)
        {
            SetStatus("十六进制视图为只读，不支持保存修改", StatusTone.Neutral);
            return false;
        }

        if (!(left ? _leftDirty : _rightDirty))
        {
            return true;
        }

        string label = left ? "左侧" : "右侧";
        FileContent? file = left ? _leftFile : _rightFile;
        DiffEditor editor = GetEditor(left);
        if (file == null || file.Error != null || file.Path.Length == 0)
        {
            SetStatus($"{label}文件内容未加载，无法保存", StatusTone.Error);
            return false;
        }

        try
        {
            var info = new FileInfo(file.Path);
            bool changedOnDisk = !info.Exists
                || info.Length != file.SizeBytes
                || info.LastWriteTimeUtc != file.LastWriteTimeUtc;
            if (changedOnDisk)
            {
                MessageBoxResult answer = MessageBox.Show(
                    this,
                    $"文件已被其他程序修改或删除：\n{file.Path}\n\n仍要覆盖保存吗？",
                    "保存修改",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning,
                    MessageBoxResult.No);
                if (answer != MessageBoxResult.Yes)
                {
                    SetStatus($"{label}文件未保存：磁盘文件已发生变化", StatusTone.Warning);
                    return false;
                }
            }

            string text = editor.Text;
            FileSaver.SaveText(file, text);
            FileContent reloaded = FileLoader.Load(file.Path);
            if (reloaded.Error == null)
            {
                if (left)
                {
                    _leftFile = reloaded;
                }
                else
                {
                    _rightFile = reloaded;
                }
            }

            if (left)
            {
                _leftSavedText = text;
            }
            else
            {
                _rightSavedText = text;
            }

            SetDirty(left, false);
            UpdateLiveMeta();
            return true;
        }
        catch (Exception ex)
        {
            SetStatus($"保存{label}文件失败：{ex.Message}", StatusTone.Error);
            return false;
        }
    }

    private bool ConfirmSideDirty(bool left)
    {
        if (!(left ? _leftDirty : _rightDirty))
        {
            return true;
        }

        string label = left ? "左侧" : "右侧";
        FileContent? file = left ? _leftFile : _rightFile;
        string name = file != null && file.Path.Length > 0 ? file.FileName : label;
        MessageBoxResult answer = MessageBox.Show(
            this,
            $"{label}文件“{name}”已修改。\n\n是否保存？",
            "未保存的修改",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question,
            MessageBoxResult.Yes);
        if (answer == MessageBoxResult.Cancel)
        {
            return false;
        }

        if (answer == MessageBoxResult.No)
        {
            return true;
        }

        return SaveSideCore(left);
    }

    private bool ConfirmLeaveFiles() => ConfirmSideDirty(true) && ConfirmSideDirty(false);

    private static int ClampRangeStart(DiffHunkLineRange range, DiffEditor editor) =>
        Math.Clamp(range.Start, 0, Math.Max(0, editor.DisplayLineCount - 1));
}
