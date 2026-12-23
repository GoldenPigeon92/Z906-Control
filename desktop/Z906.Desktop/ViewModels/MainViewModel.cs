using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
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
    private int _shutdownState;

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
    }

    public string[] AvailableLayouts { get; } = { "Remote", "Dashboard" };

    public string AppVersion { get; } = ReadVersion();

    public string AppDescription { get; } =
        "Network remote for the Logitech Z906: per-channel volume, inputs, " +
        "sound modes and on/standby – controlled via a Raspberry Pi with live " +
        "feedback over WebSocket.";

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
        if (!AutoPower || Api is null)
            return;

        if (Interlocked.Exchange(ref _shutdownState, 1) == 1)
            return;

        try
        {
            await Api.SetPowerAsync(false)
                .WaitAsync(TimeSpan.FromSeconds(2))
                .ConfigureAwait(false);
        }
        catch
        {
        }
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
        if (_suppressLayout)
            return;

        _settings.HomeLayout = layout;
        _settings.Save();

        _suppressLayout = true;
        DefaultLayout = layout == HomeLayout.Dashboard ? "Dashboard" : "Remote";
        _suppressLayout = false;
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

    private static string ReadVersion()
    {
        var asm = typeof(MainViewModel).Assembly;
        var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrEmpty(info))
        {
            var plus = info.IndexOf('+');
            return plus >= 0 ? info[..plus] : info;
        }
        return asm.GetName().Version?.ToString(3) ?? "1.2.0";
    }
}
