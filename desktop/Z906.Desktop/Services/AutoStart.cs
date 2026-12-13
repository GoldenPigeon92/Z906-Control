using System;
using System.Diagnostics;

namespace Z906.Desktop.Services;

/// <summary>
/// Enables/disables autostart via the HKCU Run key. The app starts with
/// <c>--tray</c>, i.e. minimized to the notification area.
/// </summary>
internal static class AutoStart
{
    private const string RunKey = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Z906 Control";

    public static bool IsSupported => OperatingSystem.IsWindows();

    public static bool IsEnabled()
    {
        if (!IsSupported)
            return false;

        return Run("query", RunKey, "/v", ValueName).Code == 0;
    }

    public static bool SetEnabled(bool enabled)
    {
        if (!IsSupported)
            return false;

        if (!enabled)
        {
            var result = Run("delete", RunKey, "/v", ValueName, "/f");
            return result.Code == 0 || !IsEnabled();
        }

        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe))
            return false;

        var command = $"\"{exe}\" --tray";
        return Run("add", RunKey, "/v", ValueName, "/t", "REG_SZ", "/d", command, "/f").Code == 0;
    }

    private static (int Code, string Output) Run(params string[] arguments)
    {
        var info = new ProcessStartInfo("reg.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (var argument in arguments)
            info.ArgumentList.Add(argument);

        using var process = Process.Start(info);
        if (process is null)
            return (-1, string.Empty);

        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output);
    }
}
