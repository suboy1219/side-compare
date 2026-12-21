using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SideCompare.Diff;

namespace SideCompare.Ui;

public sealed class HexLineBlock : HighlightTextBlock
{
    public static readonly DependencyProperty LineProperty = DependencyProperty.Register(
        nameof(Line),
        typeof(HexLineView),
        typeof(HexLineBlock),
        new PropertyMetadata(null, OnLineChanged));

    public static readonly DependencyProperty ChangedBrushProperty = DependencyProperty.Register(
        nameof(ChangedBrush),
        typeof(Brush),
        typeof(HexLineBlock),
        new PropertyMetadata(null, OnBrushChanged));

    public HexLineView? Line
    {
        get => (HexLineView?)GetValue(LineProperty);
        set => SetValue(LineProperty, value);
    }

    public Brush? ChangedBrush
    {
        get => (Brush?)GetValue(ChangedBrushProperty);
        set => SetValue(ChangedBrushProperty, value);
    }

    private static void OnLineChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((HexLineBlock)d).ResetHighlights();
    }

    private static void OnBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((HexLineBlock)d).Rebuild();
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

        var built = HexTextBuilder.Build(line);
        text = built.Text;
        baseRuns = built.Runs;
        return true;
    }
}
