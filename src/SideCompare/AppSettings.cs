using System.IO;
using System.Text.Json;
using SideCompare.Directories;

namespace SideCompare;

public sealed class AppSettings
{
    public string? LeftFolder { get; set; }
    public string? RightFolder { get; set; }
    public bool OnlyDifferences { get; set; }
    public string? FilterText { get; set; }
    public string? SelectedCompareType { get; set; }
    public List<CompareTypeProfile>? CustomCompareTypes { get; set; }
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
                    return settings;
                }
            }
        }
        catch (Exception)
        {
            // Settings are a convenience; never block startup because of them.
        }

        return new AppSettings();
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
