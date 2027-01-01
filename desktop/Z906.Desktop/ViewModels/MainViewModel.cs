using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Win32;
using Z906.Desktop.Services;
using Z906.Shared.Models;
using Z906.Shared.ViewModels;
using SharedMainViewModel = Z906.Shared.ViewModels.MainViewModel;

namespace Z906.Desktop.ViewModels;

public partial class MainViewModel : SharedMainViewModel
{
    private readonly AppSettings _settings;
    private bool _suppressAutostart;
    private bool _suppressAutoPower;
    private bool _suppressProfile;
    private bool _suppressLayout;
    private bool _startupPowerChecked;
    private bool _suppressConnection;
    private bool _suppressSleepPower;
    private bool _sleeping;
    private int _shutdownState;
    private int _powerHookState;

    public MainViewModel() : this(AppSettings.Load())
    {
    }

    private MainViewModel(AppSettings settings) : base(settings)
    {
        _settings = settings;

        _suppressAutostart = true;
        AutostartEnabled = AutoStart.IsEnabled();
        _suppressAutostart = false;

        _suppressAutoPower = true;
        AutoPower = _settings.AutoPower;
        _suppressAutoPower = false;

        _suppressProfile = true;
        ProfileEnabled = _settings.ProfileEnabled;
        ProfileInput = TryGetInputLabel(_settings.ProfileInput, out var profileInputLabel)
            ? profileInputLabel
            : AvailableInputs[0];
        ProfileEffect = TryGetEffectLabel(_settings.ProfileEffect, out var profileEffectLabel)
            ? profileEffectLabel
            : "Direct";
        ProfileMain = _settings.ProfileMain;
        ProfileRear = _settings.ProfileRear;
        ProfileCenter = _settings.ProfileCenter;
        ProfileSub = _settings.ProfileSub;
        _suppressProfile = false;

        _suppressLayout = true;
        DefaultLayout = _settings.HomeLayout == HomeLayout.Dashboard ? "Dashboard" : "Remote";
        CurrentLayout = _settings.HomeLayout;
        _suppressLayout = false;

        _suppressConnection = true;
        ConnectionMode = _settings.ConnectionMode == Z906.Shared.Services.ConnectionMode.LocalUsb
            ? "Local USB"
            : "Pi (HTTP)";
        SerialPort = _settings.SerialPort;
        SerialEnabled = _settings.SerialEnabled;
        _suppressConnection = false;

        _suppressSleepPower = true;
        SleepPowerControl = _settings.SleepPowerControl;
        _suppressSleepPower = false;

        if (OperatingSystem.IsWindows())
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    public string[] AvailableLayouts { get; } = { "Remote", "Dashboard" };

    public string[] AvailableConnectionModes { get; } = { "Pi (HTTP)", "Local USB" };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLocalUsb))]
    public partial string ConnectionMode { get; set; } = "Pi (HTTP)";

    [ObservableProperty] public partial string SerialPort { get; set; } = "COM9";

    [ObservableProperty] public partial bool SerialEnabled { get; set; }

    [ObservableProperty] public partial bool SleepPowerControl { get; set; }

    public bool IsLocalUsb => ConnectionMode == "Local USB";

    public override bool IsHttpConnection => !IsLocalUsb;

    public override string ConnectionDisplayName => IsLocalUsb ? "Local USB" : "Pi (HTTP)";

    public override string ConnectionTarget => IsLocalUsb
        ? (_settings.SerialEnabled ? (string.IsNullOrWhiteSpace(SerialPort) ? "COM9" : SerialPort.Trim()) : "Disabled")
        : ServerUrl;

    public override string OfflineHint => IsLocalUsb
        ? (_settings.SerialEnabled
            ? $"No data from the Z906 on {ConnectionTarget}. Check the USB serial cable, power, and COM port (if access is denied, reconnect the USB cable), then reconnect."
            : "Serial communication is disabled. Enable the serial port in settings to connect directly over USB.")
        : "No data from the backend. Check that the Raspberry Pi is powered on and reachable at the configured URL, then reconnect.";

    protected override string ConnectionErrorMessage =>
        _settings.ConnectionMode == Z906.Shared.Services.ConnectionMode.LocalUsb
            ? (_settings.SerialEnabled ? "Serial port not reachable" : "Serial communication is disabled")
            : "API not reachable";

    protected override Z906.Shared.Services.IZ906Backend? CreateBackend()
    {
        if (_settings.ConnectionMode == Z906.Shared.Services.ConnectionMode.Pi)
            return base.CreateBackend();

        return _settings.SerialEnabled
            ? new Z906.Desktop.Services.Serial.SerialBackend(_settings.SerialPort, AppVersion)
            : null;
    }

    [ObservableProperty] public partial string DefaultLayout { get; set; } = "Remote";

    [ObservableProperty] public partial bool AutostartEnabled { get; set; }

    [ObservableProperty] public partial bool AutoPower { get; set; }

    [ObservableProperty] public partial bool ProfileEnabled { get; set; }

    [ObservableProperty] public partial string ProfileInput { get; set; } = "TRS 5.1";

    [ObservableProperty] public partial string ProfileEffect { get; set; } = "Direct";

    [ObservableProperty] public partial double ProfileMain { get; set; } = 11;

    [ObservableProperty] public partial double ProfileRear { get; set; } = 18;

    [ObservableProperty] public partial double ProfileCenter { get; set; } = 10;

    [ObservableProperty] public partial double ProfileSub { get; set; } = 15;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSettingsMessage))]
    public partial string SettingsMessage { get; set; } = "";

    public bool AutostartSupported => AutoStart.IsSupported;

    public bool HasSettingsMessage => !string.IsNullOrEmpty(SettingsMessage);

    public void ToggleSettings() =>
        CurrentSection = CurrentSection == AppSection.Settings ? AppSection.Home : AppSection.Settings;

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void CaptureProfile()
    {
        if (!HasStatus)
        {
            SettingsMessage = "Connect to the Z906 first to capture its current state.";
            return;
        }

        _suppressProfile = true;
        ProfileInput = CurrentInputLabel;
        ProfileEffect = SelectedEffect;
        ProfileMain = MainLevel;
        ProfileRear = RearLevel;
        ProfileCenter = CenterLevel;
        ProfileSub = SubLevel;
        ProfileEnabled = true;
        _suppressProfile = false;

        if (TryGetInputValue(CurrentInputLabel, out var rawInput))
            _settings.ProfileInput = rawInput;
        if (TryGetEffectValue(SelectedEffect, out var rawEffect))
            _settings.ProfileEffect = rawEffect;
        _settings.ProfileMain = (int)Math.Round(MainLevel);
        _settings.ProfileRear = (int)Math.Round(RearLevel);
        _settings.ProfileCenter = (int)Math.Round(CenterLevel);
        _settings.ProfileSub = (int)Math.Round(SubLevel);
        _settings.ProfileEnabled = true;
        _settings.Save();

        SettingsMessage = "Startup profile updated from the current state.";
    }

    protected override void OnStatusApplied(Z906Status status) => KickStartupRoutine();

    private void KickStartupRoutine()
    {
        if (_startupPowerChecked)
            return;

        _startupPowerChecked = true;
        if (AutoPower)
            _ = RunStartupRoutineAsync();
    }

    private async Task RunStartupRoutineAsync()
    {
        var api = Api;
        if (api is null)
            return;

        try
        {
            if (ProfileEnabled && Standby)
            {
                try
                {
                    ApplyStatus(await api.SetVolumeAsync("main", 0));
                }
                catch
                {
                }
            }

            if (Standby)
                ApplyStatus(await api.SetPowerAsync(true));

            if (!ProfileEnabled)
                return;

            ApplyStatus(await api.SetVolumeAsync("main", 0));

            if (TryGetInputValue(ProfileInput, out var input))
                ApplyStatus(await api.SetInputAsync(input));

            if (TryGetEffectValue(ProfileEffect, out var effect))
                ApplyStatus(await api.SetEffectAsync(effect));

            ApplyStatus(await api.SetVolumeAsync("rear", (int)Math.Round(ProfileRear)));
            ApplyStatus(await api.SetVolumeAsync("center", (int)Math.Round(ProfileCenter)));
            ApplyStatus(await api.SetVolumeAsync("sub", (int)Math.Round(ProfileSub)));

            if (Mute)
                ApplyStatus(await api.SetMuteAsync(false));

            ApplyStatus(await api.SetVolumeAsync("main", (int)Math.Round(ProfileMain)));
            SettingsMessage = "Startup profile applied.";
        }
        catch
        {
            SettingsMessage = "Startup profile could not be applied.";
        }
    }

    public override async Task ShutdownAsync()
    {
        if (Interlocked.Exchange(ref _shutdownState, 1) == 1)
            return;

        if (OperatingSystem.IsWindows() && Interlocked.Exchange(ref _powerHookState, 1) == 0)
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;

        try
        {
            if (AutoPower && Api is not null)
                await Api.SetPowerAsync(false)
                    .WaitAsync(TimeSpan.FromSeconds(2))
                    .ConfigureAwait(false);
        }
        catch
        {
        }
        finally
        {
            DisposeBackend();
        }
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (!OperatingSystem.IsWindows())
            return;

        if (e.Mode == PowerModes.Suspend)
            HandleSuspend();
        else if (e.Mode == PowerModes.Resume)
            _ = HandleResumeAsync();
    }

    private void HandleSuspend()
    {
        _sleeping = true;

        try
        {
            if (SleepPowerControl && Api is not null)
                Api.SetPowerAsync(false).Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
        }
        finally
        {
            DisposeBackend();
        }
    }

    private async Task HandleResumeAsync()
    {
        _sleeping = false;

        await Task.Delay(300);
        if (_sleeping)
            return;

        await ReconnectAsync();
        if (!SleepPowerControl)
            return;

        for (var attempt = 0; attempt < 10 && !_sleeping; attempt++)
        {
            var api = Api;
            if (api is not null)
            {
                try
                {
                    await api.SetPowerAsync(true).WaitAsync(TimeSpan.FromSeconds(2));
                    return;
                }
                catch
                {
                }
            }

            await Task.Delay(1000);
        }
    }

    partial void OnSleepPowerControlChanged(bool value)
    {
        if (_suppressSleepPower)
            return;

        _settings.SleepPowerControl = value;
        _settings.Save();
    }

    partial void OnConnectionModeChanged(string value)
    {
        if (_suppressConnection)
            return;

        _settings.ConnectionMode = value == "Local USB"
            ? Z906.Shared.Services.ConnectionMode.LocalUsb
            : Z906.Shared.Services.ConnectionMode.Pi;
        _settings.Save();
        OnPropertyChanged(nameof(IsHttpConnection));
        OnPropertyChanged(nameof(ConnectionDisplayName));
        OnPropertyChanged(nameof(ConnectionTarget));
        OnPropertyChanged(nameof(OfflineHint));
        OnPropertyChanged(nameof(ShowServerUrlEditor));
        OnPropertyChanged(nameof(ShowServerUrlActions));
        SettingsMessage = _settings.ConnectionMode == Z906.Shared.Services.ConnectionMode.Pi
            ? "Using the Raspberry Pi over HTTP."
            : "Using a direct USB serial connection (off until enabled below).";
        _ = ReconnectAsync();
    }

    partial void OnSerialPortChanged(string value)
    {
        if (_suppressConnection)
            return;

        _settings.SerialPort = value.Trim();
        _settings.Save();
        OnPropertyChanged(nameof(ConnectionTarget));
        OnPropertyChanged(nameof(OfflineHint));
    }

    partial void OnSerialEnabledChanged(bool value)
    {
        if (_suppressConnection)
            return;

        _settings.SerialEnabled = value;
        _settings.Save();
        OnPropertyChanged(nameof(ConnectionTarget));
        OnPropertyChanged(nameof(OfflineHint));
        SettingsMessage = value
            ? "Serial communication enabled – the selected COM port will be opened."
            : "Serial communication disabled – no data is sent or received.";
        if (_settings.ConnectionMode == Z906.Shared.Services.ConnectionMode.LocalUsb)
            _ = ReconnectAsync();
    }

    partial void OnDefaultLayoutChanged(string value)
    {
        if (_suppressLayout)
            return;

        var layout = value == "Dashboard" ? HomeLayout.Dashboard : HomeLayout.Remote;
        _settings.HomeLayout = layout;
        _settings.Save();

        _suppressLayout = true;
        CurrentLayout = layout;
        _suppressLayout = false;
    }

    protected override void OnLayoutChanged(HomeLayout layout)
    {
    }

    partial void OnAutostartEnabledChanged(bool value)
    {
        if (_suppressAutostart)
            return;

        if (!AutoStart.SetEnabled(value))
        {
            SettingsMessage = "Autostart could not be changed.";
            _suppressAutostart = true;
            AutostartEnabled = !value;
            _suppressAutostart = false;
            return;
        }

        SettingsMessage = value
            ? "Autostart enabled – the app will start minimized in the tray."
            : "Autostart disabled.";
    }

    partial void OnAutoPowerChanged(bool value)
    {
        if (_suppressAutoPower)
            return;

        _settings.AutoPower = value;
        _settings.Save();

        SettingsMessage = value
            ? "Auto power enabled – Z906 switches on at start and to standby on quit."
            : "Auto power disabled.";
    }

    partial void OnProfileEnabledChanged(bool value)
    {
        if (_suppressProfile)
            return;
        _settings.ProfileEnabled = value;
        _settings.Save();
    }

    partial void OnProfileInputChanged(string value)
    {
        if (_suppressProfile)
            return;
        if (TryGetInputValue(value, out var raw))
        {
            _settings.ProfileInput = raw;
            _settings.Save();
        }
    }

    partial void OnProfileEffectChanged(string value)
    {
        if (_suppressProfile || !TryGetEffectValue(value, out var raw))
            return;
        _settings.ProfileEffect = raw;
        _settings.Save();
    }

    partial void OnProfileMainChanged(double value)
    {
        if (_suppressProfile)
            return;
        _settings.ProfileMain = (int)Math.Round(value);
        _settings.Save();
    }

    partial void OnProfileRearChanged(double value)
    {
        if (_suppressProfile)
            return;
        _settings.ProfileRear = (int)Math.Round(value);
        _settings.Save();
    }

    partial void OnProfileCenterChanged(double value)
    {
        if (_suppressProfile)
            return;
        _settings.ProfileCenter = (int)Math.Round(value);
        _settings.Save();
    }

    partial void OnProfileSubChanged(double value)
    {
        if (_suppressProfile)
            return;
        _settings.ProfileSub = (int)Math.Round(value);
        _settings.Save();
    }

}
