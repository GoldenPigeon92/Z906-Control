using System;
using System.IO;
using System.Text.Json;

namespace Z906.Desktop.Services;

/// <summary>
/// Persistente App-Einstellungen unter
/// <c>%LOCALAPPDATA%\Z906 Control\settings.json</c>.
/// </summary>
internal sealed class AppSettings
{
    public bool AutoPower { get; set; }

    public bool ProfileEnabled { get; set; }
    public string ProfileInput { get; set; } = "trs-5.1";
    public string ProfileEffect { get; set; } = "none";
    public int ProfileMain { get; set; } = 11;
    public int ProfileRear { get; set; } = 18;
    public int ProfileCenter { get; set; } = 10;
    public int ProfileSub { get; set; } = 15;

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Z906 Control",
        "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch
        {
            // corrupt/unreadable settings -> defaults
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            var directory = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllText(
                SettingsPath,
                JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // best effort
        }
    }
}
