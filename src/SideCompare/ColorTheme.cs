using System.Windows;
using System.Windows.Media;
using SideCompare.Interop;
using SideCompare.Ui;

namespace SideCompare;

public static class ColorTheme
{
    private static readonly IReadOnlyDictionary<string, string> LightPalette = new Dictionary<string, string>
    {
        ["AccentBrush"] = "#2563EB",
        ["AccentFillBrush"] = "#2563EB",
        ["AccentHoverBrush"] = "#1D4ED8",
        ["AccentPressedBrush"] = "#1E40AF",
        ["AccentSoftBrush"] = "#E8F0FE",
        ["InkBrush"] = "#1F2328",
        ["MutedBrush"] = "#6B7280",
        ["FaintBrush"] = "#9AA1AA",
        ["LineBrush"] = "#E4E6EB",
        ["AppBgBrush"] = "#F4F5F7",
        ["PaneBgBrush"] = "#FFFFFF",
        ["SubPaneBgBrush"] = "#FBFBFD",
        ["GutterBgBrush"] = "#FAFAFB",
        ["EmptyBgBrush"] = "#FCFCFD",
        ["EmptyIconBgBrush"] = "#F1F3F7",
        ["PreviewBgBrush"] = "#FAFBFC",
        ["InputBgBrush"] = "#F7F8FA",
        ["InputBorderBrush"] = "#E3E6EB",
        ["PlaceholderBrush"] = "#A8AEB8",
        ["IconBrush"] = "#6B7280",
        ["SubtleIconBrush"] = "#8A9199",
        ["EmptyIconBrush"] = "#9AA3AF",
        ["LineNumberBrush"] = "#A5ABB4",
        ["ToolIconBrush"] = "#4B5563",
        ["FolderIconBrush"] = "#E9B44C",
        ["FileIconBrush"] = "#BFC6D1",
        ["HoverBgBrush"] = "#F0F2F5",
        ["PressedBgBrush"] = "#E4E7ED",
        ["SubtleHoverBgBrush"] = "#E9EDF3",
        ["SubtlePressedBgBrush"] = "#DDE2EA",
        ["SegmentBgBrush"] = "#F0F2F5",
        ["SegmentHoverBgBrush"] = "#E4E7ED",
        ["SegmentSelectedBgBrush"] = "#FFFFFF",
        ["SegmentSelectedBorderBrush"] = "#DFE2E8",
        ["SecondaryBorderBrush"] = "#DFE2E8",
        ["SecondaryHoverBgBrush"] = "#F6F7F9",
        ["SecondaryHoverBorderBrush"] = "#C9CED8",
        ["SecondaryPressedBgBrush"] = "#EDEFF3",
        ["ColorSwatchHoverBrush"] = "#EDF0F4",
        ["ColorSwatchPressedBrush"] = "#DDE2EA",
        ["RowHoverBrush"] = "#F0F3F8",
        ["RowPressedBrush"] = "#E3E9F3",
        ["RowSelectedBrush"] = "#E8F0FE",
        ["RowBorderBrush"] = "#EEF0F3",
        ["TextSelectionBrush"] = "#B4D0FF",
        ["SearchMatchBrush"] = "#FFE58A",
        ["SearchCurrentBrush"] = "#FFB74D",
        ["SeparatorBrush"] = "#E2E5EA",
        ["PopupBorderBrush"] = "#D5D9E0",
        ["SwatchBorderBrush"] = "#CBD1DA",
        ["HexBadgeBgBrush"] = "#EEF2FF",
        ["HexBadgeBorderBrush"] = "#C7D2FE",
        ["HexBadgeInkBrush"] = "#3730A3",
        ["DangerBrush"] = "#D93F4A",
        ["SuccessBrush"] = "#1F9D55",
        ["WarningBrush"] = "#B47A00",
        ["ErrorBrush"] = "#D13B44",
        ["NeutralBrush"] = "#6B7280",
        ["ScrollThumbBrush"] = "#C2C7D0",
        ["ScrollThumbHoverBrush"] = "#9AA1AA",
        ["ProgressBgBrush"] = "#EDF0F4",
        ["FillerBg"] = "#F5F5F7",
        ["FillerLine"] = "#E6E7EB"
    };

    private static readonly IReadOnlyDictionary<string, string> DarkPalette = new Dictionary<string, string>
    {
        ["AccentBrush"] = "#7AB0FF",
        ["AccentFillBrush"] = "#2F6FED",
        ["AccentHoverBrush"] = "#3A7BF2",
        ["AccentPressedBrush"] = "#2459C9",
        ["AccentSoftBrush"] = "#1F2E47",
        ["InkBrush"] = "#E6EAF0",
        ["MutedBrush"] = "#A6AEBB",
        ["FaintBrush"] = "#7F8895",
        ["LineBrush"] = "#313844",
        ["AppBgBrush"] = "#15181D",
        ["PaneBgBrush"] = "#1C2027",
        ["SubPaneBgBrush"] = "#191D23",
        ["GutterBgBrush"] = "#171B20",
        ["EmptyBgBrush"] = "#181C22",
        ["EmptyIconBgBrush"] = "#252B34",
        ["PreviewBgBrush"] = "#1A1F26",
        ["InputBgBrush"] = "#242A33",
        ["InputBorderBrush"] = "#3A4350",
        ["PlaceholderBrush"] = "#6F7886",
        ["IconBrush"] = "#9BA5B3",
        ["SubtleIconBrush"] = "#7D8795",
        ["EmptyIconBrush"] = "#6F7987",
        ["LineNumberBrush"] = "#6E7886",
        ["ToolIconBrush"] = "#A9B2BF",
        ["FolderIconBrush"] = "#D9A63E",
        ["FileIconBrush"] = "#8792A0",
        ["HoverBgBrush"] = "#282F39",
        ["PressedBgBrush"] = "#333C49",
        ["SubtleHoverBgBrush"] = "#29313B",
        ["SubtlePressedBgBrush"] = "#353F4C",
        ["SegmentBgBrush"] = "#232932",
        ["SegmentHoverBgBrush"] = "#333C49",
        ["SegmentSelectedBgBrush"] = "#333D4B",
        ["SegmentSelectedBorderBrush"] = "#485466",
        ["SecondaryBorderBrush"] = "#3C4553",
        ["SecondaryHoverBgBrush"] = "#2A313B",
        ["SecondaryHoverBorderBrush"] = "#4E5A6B",
        ["SecondaryPressedBgBrush"] = "#343D4A",
        ["ColorSwatchHoverBrush"] = "#2B323D",
        ["ColorSwatchPressedBrush"] = "#373F4C",
        ["RowHoverBrush"] = "#252C35",
        ["RowPressedBrush"] = "#303845",
        ["RowSelectedBrush"] = "#243552",
        ["RowBorderBrush"] = "#2B323D",
        ["TextSelectionBrush"] = "#2F5488",
        ["SearchMatchBrush"] = "#5C4A12",
        ["SearchCurrentBrush"] = "#8A5A10",
        ["SeparatorBrush"] = "#303844",
        ["PopupBorderBrush"] = "#3E4754",
        ["SwatchBorderBrush"] = "#4A5362",
        ["HexBadgeBgBrush"] = "#232B47",
        ["HexBadgeBorderBrush"] = "#3B4A7B",
        ["HexBadgeInkBrush"] = "#A9BCFF",
        ["DangerBrush"] = "#F87171",
        ["SuccessBrush"] = "#4ADE80",
        ["WarningBrush"] = "#FBBF24",
        ["ErrorBrush"] = "#F87171",
        ["NeutralBrush"] = "#A6AEBB",
        ["ScrollThumbBrush"] = "#48515F",
        ["ScrollThumbHoverBrush"] = "#667283",
        ["ProgressBgBrush"] = "#2B323D",
        ["FillerBg"] = "#1B2026",
        ["FillerLine"] = "#2A3039"
    };

    private static ColorScheme _lightColors = new();
    private static ColorScheme _darkColors = CreateDarkScheme();

    public static event Action? ThemeChanged;

    public static AppTheme CurrentTheme { get; private set; } = AppTheme.Light;

    public static ColorScheme CurrentColors { get; private set; } = new();

    public static ColorScheme DefaultScheme(AppTheme theme)
    {
        return theme == AppTheme.Dark ? CreateDarkScheme() : new ColorScheme();
    }

    public static ColorScheme Normalize(ColorScheme? scheme, AppTheme theme = AppTheme.Light)
    {
        var defaults = DefaultScheme(theme);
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

    public static AppTheme ParseTheme(string? value)
    {
        return string.Equals(value, "Dark", StringComparison.OrdinalIgnoreCase)
            ? AppTheme.Dark
            : AppTheme.Light;
    }

    public static ColorScheme GetColors(AppTheme theme)
    {
        return (theme == AppTheme.Dark ? _darkColors : _lightColors).Clone();
    }

    public static void Initialize(AppSettings settings)
    {
        _lightColors = Normalize(settings.Colors, AppTheme.Light);
        _darkColors = Normalize(settings.DarkColors, AppTheme.Dark);
        CurrentTheme = ParseTheme(settings.Theme);
        CurrentColors = GetColors(CurrentTheme);
        ApplyResources();
    }

    public static void SetTheme(AppTheme theme)
    {
        if (CurrentTheme == theme)
        {
            return;
        }

        CurrentTheme = theme;
        CurrentColors = GetColors(theme);
        ApplyResources();
    }

    public static void SetScheme(ColorScheme scheme)
    {
        ColorScheme normalized = Normalize(scheme, CurrentTheme);
        if (CurrentTheme == AppTheme.Dark)
        {
            _darkColors = normalized;
        }
        else
        {
            _lightColors = normalized;
        }

        CurrentColors = normalized.Clone();
        ApplyResources();
    }

    public static void SaveTo(AppSettings settings)
    {
        settings.Theme = CurrentTheme == AppTheme.Dark ? "Dark" : "Light";
        settings.Colors = _lightColors.Clone();
        settings.DarkColors = _darkColors.Clone();
    }

    public static void Persist()
    {
        var settings = AppSettings.Load();
        SaveTo(settings);
        settings.Save();
    }

    public static void AttachWindow(Window window)
    {
        window.SourceInitialized += (_, _) => WindowTheme.Apply(window, CurrentTheme == AppTheme.Dark);
    }

    private static void ApplyResources()
    {
        var application = Application.Current;
        if (application == null)
        {
            return;
        }

        var resources = application.Resources;
        var palette = CurrentTheme == AppTheme.Dark ? DarkPalette : LightPalette;
        foreach (var entry in palette)
        {
            resources[entry.Key] = CreateBrush(entry.Value);
        }

        resources["AccentColor"] = ParseColor(palette["AccentBrush"]);
        resources["FillerBrush"] = CreateFillerBrush(palette["FillerBg"], palette["FillerLine"]);
        ApplyDiffColors(resources, CurrentColors);
        ApplySystemColors(resources);

        foreach (Window window in application.Windows)
        {
            WindowTheme.Apply(window, CurrentTheme == AppTheme.Dark);
        }

        ThemeChanged?.Invoke();
    }

    private static void ApplyDiffColors(ResourceDictionary resources, ColorScheme scheme)
    {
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

    private static void ApplySystemColors(ResourceDictionary resources)
    {
        resources[SystemColors.WindowBrushKey] = resources["PaneBgBrush"];
        resources[SystemColors.WindowTextBrushKey] = resources["InkBrush"];
        resources[SystemColors.ControlBrushKey] = resources["PaneBgBrush"];
        resources[SystemColors.ControlTextBrushKey] = resources["InkBrush"];
        resources[SystemColors.HighlightBrushKey] = resources["AccentFillBrush"];
        resources[SystemColors.HighlightTextBrushKey] = Brushes.White;
        resources[SystemColors.InactiveSelectionHighlightBrushKey] = resources["AccentSoftBrush"];
        resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = resources["InkBrush"];
        resources[SystemColors.GrayTextBrushKey] = resources["MutedBrush"];
        resources[SystemColors.MenuBrushKey] = resources["PaneBgBrush"];
        resources[SystemColors.MenuTextBrushKey] = resources["InkBrush"];
        resources[SystemColors.InfoBrushKey] = resources["PaneBgBrush"];
        resources[SystemColors.InfoTextBrushKey] = resources["InkBrush"];
    }

    public static Brush ToBrush(string? text)
    {
        return HexColor.TryParse(text, out byte red, out byte green, out byte blue)
            ? CreateBrush(red, green, blue)
            : Brushes.Transparent;
    }

    public static Brush GetBrush(string key)
    {
        return Application.Current?.Resources[key] as Brush ?? Brushes.Transparent;
    }

    public static Brush GetStatusBrush(StatusTone tone)
    {
        string key = tone switch
        {
            StatusTone.Success => "SuccessBrush",
            StatusTone.Warning => "WarningBrush",
            StatusTone.Error => "ErrorBrush",
            _ => "NeutralBrush"
        };

        return GetBrush(key);
    }

    private static ColorScheme CreateDarkScheme()
    {
        return new ColorScheme
        {
            SameBackground = "#1D2128",
            LeftOnlyBackground = "#3A2026",
            LeftOnlyAccent = "#F87171",
            RightOnlyBackground = "#1F3B2B",
            RightOnlyAccent = "#4ADE80",
            DifferentBackground = "#3B331C",
            DifferentAccent = "#FACC15",
            RemovedRunBackground = "#6B2B34",
            AddedRunBackground = "#285B3C"
        };
    }

    private static SolidColorBrush CreateBrush(string hex)
    {
        Color color = ParseColor(hex);
        return CreateBrush(color.R, color.G, color.B);
    }

    private static SolidColorBrush CreateBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }

    private static Color ParseColor(string hex)
    {
        HexColor.TryParse(hex, out byte red, out byte green, out byte blue);
        return Color.FromRgb(red, green, blue);
    }

    private static DrawingBrush CreateFillerBrush(string backgroundHex, string lineHex)
    {
        var linePen = new Pen(CreateBrush(lineHex), 1);
        linePen.Freeze();

        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(
            CreateBrush(backgroundHex),
            null,
            new RectangleGeometry(new Rect(0, 0, 9, 9))));
        drawing.Children.Add(new GeometryDrawing(
            null,
            linePen,
            new LineGeometry(new Point(0, 9), new Point(9, 0))));
        drawing.Freeze();

        var brush = new DrawingBrush(drawing)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 9, 9),
            ViewportUnits = BrushMappingMode.Absolute
        };
        brush.Freeze();
        return brush;
    }
}
