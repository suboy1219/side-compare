using System.Text.Json.Serialization;

namespace SideCompare.Directories;

public sealed class CompareTypeGroup
{
    public string Name { get; set; } = string.Empty;

    public string FilterText { get; set; } = string.Empty;

    [JsonIgnore]
    public bool BuiltIn { get; init; }

    [JsonIgnore]
    public bool IsCreateNew { get; init; }

    public CompareTypeGroup Clone()
    {
        return new CompareTypeGroup
        {
            Name = Name,
            FilterText = FilterText,
            BuiltIn = BuiltIn,
            IsCreateNew = IsCreateNew
        };
    }

    public override string ToString()
    {
        return Name;
    }
}
