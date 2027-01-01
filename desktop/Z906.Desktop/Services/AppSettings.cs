using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Z906.Shared.Services;
using Z906.Shared.ViewModels;

namespace Z906.Desktop.Services;

/// <summary>
/// Persistente App-Einstellungen unter
/// <c>%LOCALAPPDATA%\Z906 Control\settings.json</c>.
/// </summary>
internal sealed class AppSettings : IServerUrlStore
{
    public string ServerUrl { get; set; } = "http://192.168.0.75:8086";

    public ConnectionMode ConnectionMode { get; set; } = ConnectionMode.Pi;
    public string SerialPort { get; set; } = "COM9";
    public bool SerialEnabled { get; set; }
    public bool SleepPowerControl { get; set; }

    public HomeLayout HomeLayout { get; set; } = HomeLayout.Remote;

    public bool AutoPower { get; set; }

    public bool ProfileEnabled { get; set; }
    public string ProfileInput { get; set; } = "trs-5.1";
    public string ProfileEffect { get; set; } = "none";
    public int ProfileMain { get; set; } = 11;
    public int ProfileRear { get; set; } = 18;
    public int ProfileCenter { get; set; } = 10;
    public int ProfileSub { get; set; } = 15;

    private readonly object _saveLock = new();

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

    public Task<string?> LoadAsync(CancellationToken ct = default)
        => Task.FromResult<string?>(ServerUrl);

    public Task SaveAsync(string serverUrl, CancellationToken ct = default)
    {
        ServerUrl = serverUrl;
        Save();
        return Task.CompletedTask;
    }

    public void Save()
    {
        lock (_saveLock)
        {
            var tempPath = SettingsPath + ".tmp";
            try
            {
                var directory = Path.GetDirectoryName(SettingsPath);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                File.WriteAllText(
                    tempPath,
                    JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(tempPath, SettingsPath, overwrite: true);
            }
            catch
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch
                {
                }
            }
        }
    }
}
