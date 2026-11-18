using System.Windows;
using System.Windows.Media;
using SideCompare.Ui;

namespace SideCompare;

public static class ColorTheme
{
    public static ColorScheme Normalize(ColorScheme? scheme)
    {
        var defaults = new ColorScheme();
        if (scheme == null)
        {
            return defaults;
        }

        return new ColorScheme
        {
            SameBackground = HexColor.Normalize(scheme.SameBackground, defaults.SameBackground),
            LeftOnlyBackground = HexColor.Normalize(scheme.LeftOnlyBackground, defaults.LeftOnlyBackground),
            LeftOnlyAccent = HexColor.Normalize(scheme.LeftOnlyAccent, defaults.LeftOnlyAccent),
            RightOnlyBackground = HexColor.Normalize(scheme.RightOnlyBackground, defaults.RightOnlyBackground),
            RightOnlyAccent = HexColor.Normalize(scheme.RightOnlyAccent, defaults.RightOnlyAccent),
            DifferentBackground = HexColor.Normalize(scheme.DifferentBackground, defaults.DifferentBackground),
            DifferentAccent = HexColor.Normalize(scheme.DifferentAccent, defaults.DifferentAccent),
            RemovedRunBackground = HexColor.Normalize(scheme.RemovedRunBackground, defaults.RemovedRunBackground),
            AddedRunBackground = HexColor.Normalize(scheme.AddedRunBackground, defaults.AddedRunBackground)
        };
    }

    public static void Apply(ColorScheme scheme)
    {
        var resources = Application.Current.Resources;
        resources["SameBgBrush"] = CreateBrush(scheme.SameBackground);
        resources["RemovedBgBrush"] = CreateBrush(scheme.LeftOnlyBackground);
        resources["RemovedAccentBrush"] = CreateBrush(scheme.LeftOnlyAccent);
        resources["AddedBgBrush"] = CreateBrush(scheme.RightOnlyBackground);
        resources["AddedAccentBrush"] = CreateBrush(scheme.RightOnlyAccent);
        resources["ChangedBgBrush"] = CreateBrush(scheme.DifferentBackground);
        resources["ChangedAccentBrush"] = CreateBrush(scheme.DifferentAccent);
        resources["RemovedRunBrush"] = CreateBrush(scheme.RemovedRunBackground);
        resources["AddedRunBrush"] = CreateBrush(scheme.AddedRunBackground);
    }

    public static Brush ToBrush(string? text)
    {
        return HexColor.TryParse(text, out byte red, out byte green, out byte blue)
            ? CreateBrush(red, green, blue)
            : Brushes.Transparent;
    }

    private static SolidColorBrush CreateBrush(string hex)
    {
        HexColor.TryParse(hex, out byte red, out byte green, out byte blue);
        return CreateBrush(red, green, blue);
    }

    private static SolidColorBrush CreateBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
