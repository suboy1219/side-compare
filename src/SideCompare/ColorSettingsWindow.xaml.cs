using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SideCompare.Ui;

namespace SideCompare;

public partial class ColorSettingsWindow : Window
{
    private static readonly string[] Palette =
    [
        "#FFFFFF", "#F7F8FA", "#F1F5F9", "#E2E8F0",
        "#FDECEE", "#FBC4C9", "#F87171", "#D93F4A",
        "#E9F7EE", "#B9E7C7", "#4ADE80", "#2E9E5B",
        "#FFF8E1", "#FFE9A8", "#FACC15", "#D9A400",
        "#E8F0FE", "#BFDBFE", "#60A5FA", "#2563EB",
        "#F3E8FF", "#DDD6FE", "#C084FC", "#7C3AED"
    ];

    private TextBox? _swatchTarget;

    public ColorSettingsWindow(ColorScheme scheme)
    {
        InitializeComponent();

        ColorScheme current = ColorTheme.Normalize(scheme);
        SameBgBox.Text = current.SameBackground;
        LeftOnlyBgBox.Text = current.LeftOnlyBackground;
        LeftOnlyAccentBox.Text = current.LeftOnlyAccent;
        RightOnlyBgBox.Text = current.RightOnlyBackground;
        RightOnlyAccentBox.Text = current.RightOnlyAccent;
        DifferentBgBox.Text = current.DifferentBackground;
        DifferentAccentBox.Text = current.DifferentAccent;
        RemovedRunBox.Text = current.RemovedRunBackground;
        AddedRunBox.Text = current.AddedRunBackground;

        BuildPalette();
        Loaded += (_, _) => SameBgBox.Focus();
    }

    public ColorScheme Scheme { get; private set; } = new();

    private void BuildPalette()
    {
        var borderBrush = new SolidColorBrush(Color.FromRgb(0xCB, 0xD1, 0xDA));
        borderBrush.Freeze();
        foreach (string hex in Palette)
        {
            var button = new Button
            {
                Width = 22,
                Height = 22,
                Margin = new Thickness(2),
                Tag = hex,
                ToolTip = hex,
                Style = (Style)FindResource("ColorSwatchButton"),
                Content = new Border
                {
                    CornerRadius = new CornerRadius(3),
                    BorderThickness = new Thickness(1),
                    BorderBrush = borderBrush,
                    Background = ColorTheme.ToBrush(hex)
                }
            };
            button.Click += PaletteSwatch_Click;
            PalettePanel.Children.Add(button);
        }
    }

    private void Swatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not TextBox target)
        {
            return;
        }

        _swatchTarget = target;
        PalettePopup.PlacementTarget = button;
        PalettePopup.IsOpen = true;
    }

    private void PaletteSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (_swatchTarget == null || sender is not Button button || button.Tag is not string hex)
        {
            return;
        }

        _swatchTarget.Text = hex;
        _swatchTarget.Focus();
        _swatchTarget.SelectAll();
        PalettePopup.IsOpen = false;
        ShowError(null);
    }

    private void ColorText_Changed(object sender, TextChangedEventArgs e)
    {
        ShowError(null);
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        var defaults = new ColorScheme();
        SameBgBox.Text = defaults.SameBackground;
        LeftOnlyBgBox.Text = defaults.LeftOnlyBackground;
        LeftOnlyAccentBox.Text = defaults.LeftOnlyAccent;
        RightOnlyBgBox.Text = defaults.RightOnlyBackground;
        RightOnlyAccentBox.Text = defaults.RightOnlyAccent;
        DifferentBgBox.Text = defaults.DifferentBackground;
        DifferentAccentBox.Text = defaults.DifferentAccent;
        RemovedRunBox.Text = defaults.RemovedRunBackground;
        AddedRunBox.Text = defaults.AddedRunBackground;
        ShowError(null);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!TryRead(SameBgBox, "内容相同", out string same)
            || !TryRead(LeftOnlyBgBox, "仅左侧存在（背景）", out string leftBackground)
            || !TryRead(LeftOnlyAccentBox, "仅左侧存在（标记）", out string leftAccent)
            || !TryRead(RightOnlyBgBox, "仅右侧存在（背景）", out string rightBackground)
            || !TryRead(RightOnlyAccentBox, "仅右侧存在（标记）", out string rightAccent)
            || !TryRead(DifferentBgBox, "内容不同（背景）", out string differentBackground)
            || !TryRead(DifferentAccentBox, "内容不同（标记）", out string differentAccent)
            || !TryRead(RemovedRunBox, "删除的高亮", out string removedRun)
            || !TryRead(AddedRunBox, "新增的高亮", out string addedRun))
        {
            return;
        }

        Scheme = new ColorScheme
        {
            SameBackground = same,
            LeftOnlyBackground = leftBackground,
            LeftOnlyAccent = leftAccent,
            RightOnlyBackground = rightBackground,
            RightOnlyAccent = rightAccent,
            DifferentBackground = differentBackground,
            DifferentAccent = differentAccent,
            RemovedRunBackground = removedRun,
            AddedRunBackground = addedRun
        };
        DialogResult = true;
    }

    private bool TryRead(TextBox box, string label, out string hex)
    {
        if (HexColor.TryParse(box.Text, out byte red, out byte green, out byte blue))
        {
            hex = HexColor.Format(red, green, blue);
            return true;
        }

        hex = string.Empty;
        ShowError($"{label} 的颜色格式不正确，请使用 #RRGGBB。");
        box.Focus();
        box.SelectAll();
        return false;
    }

    private void ShowError(string? message)
    {
        ErrorText.Text = message ?? string.Empty;
        ErrorText.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
    }
}
