using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using SideCompare.Diff;

namespace SideCompare.Ui;

public sealed class HexLineBlock : TextBlock
{
    public static readonly DependencyProperty LineProperty = DependencyProperty.Register(
        nameof(Line),
        typeof(HexLineView),
        typeof(HexLineBlock),
        new PropertyMetadata(null, OnContentChanged));

    public static readonly DependencyProperty ChangedBrushProperty = DependencyProperty.Register(
        nameof(ChangedBrush),
        typeof(Brush),
        typeof(HexLineBlock),
        new PropertyMetadata(null, OnContentChanged));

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

    private static void OnContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((HexLineBlock)d).Rebuild();
    }

    private void Rebuild()
    {
        Inlines.Clear();
        var line = Line;
        if (line == null)
        {
            return;
        }

        for (int i = 0; i < BinaryDiffer.BytesPerRow; i++)
        {
            bool present = line.IsPresent(i);
            var run = new Run(present ? line.GetByte(i).ToString("X2") : "  ");
            if (present && line.IsChanged(i) && ChangedBrush != null)
            {
                run.Background = ChangedBrush;
            }

            Inlines.Add(run);
            if (i < BinaryDiffer.BytesPerRow - 1)
            {
                Inlines.Add(new Run(" "));
            }

            if (i == 7)
            {
                Inlines.Add(new Run(" "));
            }
        }

        Inlines.Add(new Run("  "));
        for (int i = 0; i < BinaryDiffer.BytesPerRow; i++)
        {
            bool present = line.IsPresent(i);
            byte value = present ? line.GetByte(i) : (byte)0;
            char glyph = present && value >= 0x20 && value <= 0x7E ? (char)value : present ? '.' : ' ';
            var run = new Run(glyph.ToString());
            if (present && line.IsChanged(i) && ChangedBrush != null)
            {
                run.Background = ChangedBrush;
            }

            Inlines.Add(run);
        }
    }
}
