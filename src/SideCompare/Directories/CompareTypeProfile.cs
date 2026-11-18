using System.Text.Json.Serialization;

namespace SideCompare.Directories;

public sealed class CompareTypeProfile
{
    public string Name { get; set; } = string.Empty;

    public string Patterns { get; set; } = string.Empty;

    [JsonIgnore]
    public bool BuiltIn { get; init; }

    [JsonIgnore]
    public bool IsCustomPlaceholder { get; init; }

    public CompareTypeProfile Clone()
    {
        return new CompareTypeProfile
        {
            Name = Name,
            Patterns = Patterns,
            BuiltIn = BuiltIn,
            IsCustomPlaceholder = IsCustomPlaceholder
        };
    }
}
