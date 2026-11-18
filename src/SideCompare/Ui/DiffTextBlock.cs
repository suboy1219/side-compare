using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using SideCompare.Diff;

namespace SideCompare.Ui;

public sealed class DiffTextBlock : TextBlock
{
    public static readonly DependencyProperty LineProperty = DependencyProperty.Register(
        nameof(Line),
        typeof(LineView),
        typeof(DiffTextBlock),
        new PropertyMetadata(null, OnContentChanged));

    public static readonly DependencyProperty ChangedBrushProperty = DependencyProperty.Register(
        nameof(ChangedBrush),
        typeof(Brush),
        typeof(DiffTextBlock),
        new PropertyMetadata(null, OnContentChanged));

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

    private static void OnContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((DiffTextBlock)d).Rebuild();
    }

    private void Rebuild()
    {
        Inlines.Clear();
        var line = Line;
        if (line == null)
        {
            return;
        }

        if (line.Runs == null || line.Runs.Count == 0)
        {
            Inlines.Add(new Run(line.Text));
            return;
        }

        foreach (var segment in line.Runs)
        {
            if (segment.Text.Length == 0)
            {
                continue;
            }

            var run = new Run(segment.Text);
            if (segment.Changed && ChangedBrush != null)
            {
                run.Background = ChangedBrush;
            }

            Inlines.Add(run);
        }
    }
}
