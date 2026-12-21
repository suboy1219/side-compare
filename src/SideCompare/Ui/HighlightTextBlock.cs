using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using SideCompare.Diff;

namespace SideCompare.Ui;

public abstract class HighlightTextBlock : TextBlock
{
    private static int s_appearanceVersion;

    private int _selectionStart = -1;
    private int _selectionEnd = -1;
    private IReadOnlyList<TextSpan>? _searchSpans;
    private TextSpan? _currentSearchSpan;
    private int _appearanceVersion;

    protected HighlightTextBlock()
    {
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
    }

    protected abstract Brush? RenderChangedBrush { get; }

    protected abstract bool TryGetLine(out string text, out IReadOnlyList<TextRun>? baseRuns);

    public static void InvalidateAppearance()
    {
        s_appearanceVersion++;
    }

    public void ApplyHighlights(
        int selectionStart,
        int selectionEnd,
        IReadOnlyList<TextSpan>? searchSpans,
        TextSpan? currentSearchSpan,
        bool force = false)
    {
        int appearanceVersion = s_appearanceVersion;
        if (!force
            && _appearanceVersion == appearanceVersion
            && _selectionStart == selectionStart
            && _selectionEnd == selectionEnd
            && ReferenceEquals(_searchSpans, searchSpans)
            && Equals(_currentSearchSpan, currentSearchSpan))
        {
            return;
        }

        _selectionStart = selectionStart;
        _selectionEnd = selectionEnd;
        _searchSpans = searchSpans;
        _currentSearchSpan = currentSearchSpan;
        _appearanceVersion = appearanceVersion;
        Rebuild();
    }

    protected void ResetHighlights()
    {
        _selectionStart = -1;
        _selectionEnd = -1;
        _searchSpans = null;
        _currentSearchSpan = null;
        Rebuild();
    }

    protected void Rebuild()
    {
        _appearanceVersion = s_appearanceVersion;
        Inlines.Clear();
        if (!TryGetLine(out string text, out IReadOnlyList<TextRun>? baseRuns) || string.IsNullOrEmpty(text))
        {
            return;
        }

        var runs = LineHighlightBuilder.Build(
            text,
            baseRuns,
            _searchSpans,
            _currentSearchSpan,
            _selectionStart,
            _selectionEnd);

        foreach (var styled in runs)
        {
            var run = new Run(styled.Text);
            Brush? background = ResolveBackground(styled);
            if (background != null)
            {
                run.Background = background;
            }

            Inlines.Add(run);
        }
    }

    private Brush? ResolveBackground(StyledTextRun styled)
    {
        return styled.Highlight switch
        {
            HighlightKind.Selection => FindBrush("TextSelectionBrush"),
            HighlightKind.CurrentSearch => FindBrush("SearchCurrentBrush"),
            HighlightKind.Search => FindBrush("SearchMatchBrush"),
            _ => styled.Changed ? RenderChangedBrush : null
        };
    }

    private Brush? FindBrush(string key)
    {
        return TryFindResource(key) as Brush
            ?? Application.Current?.TryFindResource(key) as Brush;
    }
}
