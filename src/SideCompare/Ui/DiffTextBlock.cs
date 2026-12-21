using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SideCompare.Diff;

namespace SideCompare.Ui;

public sealed class DiffTextBlock : HighlightTextBlock
{
    public static readonly DependencyProperty LineProperty = DependencyProperty.Register(
        nameof(Line),
        typeof(LineView),
        typeof(DiffTextBlock),
        new PropertyMetadata(null, OnLineChanged));

    public static readonly DependencyProperty ChangedBrushProperty = DependencyProperty.Register(
        nameof(ChangedBrush),
        typeof(Brush),
        typeof(DiffTextBlock),
        new PropertyMetadata(null, OnBrushChanged));

    public LineView? Line
    {
        get => (LineView?)GetValue(LineProperty);
        set => SetValue(LineProperty, value);
    }

    public Brush? ChangedBrush
    {
        get => (Brush?)GetValue(ChangedBrushProperty);
        set => SetValue(ChangedBrushProperty, value);
    }

    private static void OnLineChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((DiffTextBlock)d).ResetHighlights();
    }

    private static void OnBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((DiffTextBlock)d).Rebuild();
    }

    protected override Brush? RenderChangedBrush => ChangedBrush;

    protected override bool TryGetLine(out string text, out IReadOnlyList<TextRun>? baseRuns)
    {
        var line = Line;
        if (line == null)
        {
            text = string.Empty;
            baseRuns = null;
            return false;
        }

        text = line.Text;
        baseRuns = line.Runs;
        return true;
    }
}
