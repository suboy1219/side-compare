using System.IO;
using System.Text.Json;
using SideCompare.Directories;

namespace SideCompare;

public sealed class AppSettings
{
    private const int CurrentExclusionRulesVersion = 1;

    public string? LeftFolder { get; set; }
    public string? RightFolder { get; set; }
    public List<string>? LeftFolderHistory { get; set; }
    public List<string>? RightFolderHistory { get; set; }
    public bool OnlyDifferences { get; set; }
    public bool FullSpeed { get; set; }
    public string? FilterText { get; set; }
    public string? SelectedCompareType { get; set; }
    public List<CompareTypeGroup>? CustomCompareTypes { get; set; }
    public List<DirectoryExclusionRule>? ExclusionRules { get; set; }
    public int ExclusionRulesVersion { get; set; }
    public Dictionary<string, List<string>>? RestoredDirectories { get; set; }
    public string? Theme { get; set; }
    public ColorScheme? Colors { get; set; }
    public ColorScheme? DarkColors { get; set; }
    public double Width { get; set; } = 1400;
    public double Height { get; set; } = 900;
    public bool Maximized { get; set; }

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SideCompare",
        "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                string json = File.ReadAllText(SettingsPath);
                var settings = JsonSerializer.Deserialize<AppSettings>(json);
                if (settings != null)
                {
                    settings.Migrate();
                    return settings;
                }
            }
        }
        catch (Exception)
        {
            // Settings are a convenience; never block startup because of them.
        }

        return new AppSettings { ExclusionRulesVersion = CurrentExclusionRulesVersion };
    }

    private void Migrate()
    {
        if (ExclusionRulesVersion >= CurrentExclusionRulesVersion)
        {
            return;
        }

        if (ExclusionRules != null)
        {
            ExclusionRules = DirectoryExclusions.EnsureRule(
                ExclusionRules,
                DirectoryExclusions.DotPrefixRule);
        }

        ExclusionRulesVersion = CurrentExclusionRulesVersion;
    }

    public void Save()
    {
        try
        {
            string? directory = Path.GetDirectoryName(SettingsPath);
            if (directory != null)
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception)
        {
            // Ignore settings write failures.
        }
    }
}
