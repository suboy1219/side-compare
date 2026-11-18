namespace SideCompare;

public sealed class ColorScheme
{
    public string SameBackground { get; set; } = "#FFFFFF";
    public string LeftOnlyBackground { get; set; } = "#FDECEE";
    public string LeftOnlyAccent { get; set; } = "#D93F4A";
    public string RightOnlyBackground { get; set; } = "#E9F7EE";
    public string RightOnlyAccent { get; set; } = "#2E9E5B";
    public string DifferentBackground { get; set; } = "#FFF8E1";
    public string DifferentAccent { get; set; } = "#D9A400";
    public string RemovedRunBackground { get; set; } = "#FBC4C9";
    public string AddedRunBackground { get; set; } = "#B9E7C7";

    public ColorScheme Clone()
    {
        return new ColorScheme
        {
            SameBackground = SameBackground,
            LeftOnlyBackground = LeftOnlyBackground,
            LeftOnlyAccent = LeftOnlyAccent,
            RightOnlyBackground = RightOnlyBackground,
            RightOnlyAccent = RightOnlyAccent,
            DifferentBackground = DifferentBackground,
            DifferentAccent = DifferentAccent,
            RemovedRunBackground = RemovedRunBackground,
            AddedRunBackground = AddedRunBackground
        };
    }
}
