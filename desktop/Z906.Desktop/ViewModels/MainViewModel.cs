using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Z906.Desktop.Models;
using Z906.Desktop.Services;

namespace Z906.Desktop.ViewModels;

public enum AppSection
{
    Home,
    Master,
    Channels,
    InputEffects,
    Power,
    Status,
    Settings,
    About,
}

public partial class MainViewModel : ViewModelBase
{
    private static readonly IBrush ConnectedBrush = new SolidColorBrush(Color.Parse("#3ECF8E"));
    private static readonly IBrush DisconnectedBrush = new SolidColorBrush(Color.Parse("#E5534B"));

    private readonly Dictionary<string, CancellationTokenSource> _volumeDebounce = new();
    private Z906ApiClient? _api;
    private StatusWebSocketClient? _live;
    private CancellationTokenSource? _lifetime;
    private bool _applyingStatus;
    private bool _suppressSelection;
    private bool _suppressAutostart;
    private bool _suppressAutoPower;
    private bool _suppressProfile;
    private bool _startupPowerChecked;
    private int _shutdownState;
    private readonly AppSettings _settings;

    public MainViewModel()
    {
        _settings = AppSettings.Load();

        if (!Design.IsDesignMode)
        {
            _suppressAutostart = true;
            AutostartEnabled = AutoStart.IsEnabled();
            _suppressAutostart = false;

            _suppressAutoPower = true;
            AutoPower = _settings.AutoPower;
            _suppressAutoPower = false;

            _suppressProfile = true;
            ProfileEnabled = _settings.ProfileEnabled;
            ProfileInput = InputValueToLabel.TryGetValue(_settings.ProfileInput, out var profileInputLabel)
                ? profileInputLabel
                : AvailableInputs[0];
            ProfileEffect = AvailableEffects.Contains(_settings.ProfileEffect)
                ? _settings.ProfileEffect
                : "none";
            ProfileMain = _settings.ProfileMain;
            ProfileRear = _settings.ProfileRear;
            ProfileCenter = _settings.ProfileCenter;
            ProfileSub = _settings.ProfileSub;
            _suppressProfile = false;

            _ = ConnectAsync();
        }
    }

    private static readonly (string Label, string Value)[] InputOptions =
    {
        ("1 (trs-5.1)", "trs-5.1"),
        ("2 (rca-2.0)", "rca-2.0"),
        ("3 (optical-1)", "optical-1"),
        ("4 (optical-2)", "optical-2"),
        ("5 (coaxial)", "coaxial"),
        ("AUX", "aux"),
    };

    private static readonly Dictionary<string, string> InputLabelToValue =
        InputOptions.ToDictionary(o => o.Label, o => o.Value);

    private static readonly Dictionary<string, string> InputValueToLabel =
        InputOptions.ToDictionary(o => o.Value, o => o.Label);

    public string[] AvailableInputs { get; } =
        InputOptions.Select(o => o.Label).ToArray();

    public string[] AvailableEffects { get; } = { "3d", "2.1", "4.1", "none" };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHome))]
    [NotifyPropertyChangedFor(nameof(IsMaster))]
    [NotifyPropertyChangedFor(nameof(IsChannels))]
    [NotifyPropertyChangedFor(nameof(IsInputEffects))]
    [NotifyPropertyChangedFor(nameof(IsPower))]
    [NotifyPropertyChangedFor(nameof(IsStatus))]
    [NotifyPropertyChangedFor(nameof(IsSettings))]
    [NotifyPropertyChangedFor(nameof(IsAbout))]
    [NotifyPropertyChangedFor(nameof(SectionTitle))]
    public partial AppSection CurrentSection { get; set; } = AppSection.Home;

    public string AppVersion { get; } = ReadVersion();

    public string AppDescription { get; } =
        "Network remote for the Logitech Z906: per-channel volume, inputs, " +
        "sound modes and on/standby – controlled via a Raspberry Pi with live " +
        "feedback over WebSocket.";

    [ObservableProperty]
    public partial string ServerUrl { get; set; } = "http://192.168.0.75:8086";

    [ObservableProperty]
    public partial bool AutostartEnabled { get; set; }

    [ObservableProperty]
    public partial bool AutoPower { get; set; }

    [ObservableProperty]
    public partial bool ProfileEnabled { get; set; }

    [ObservableProperty]
    public partial string ProfileInput { get; set; } = "1 (trs-5.1)";

    [ObservableProperty]
    public partial string ProfileEffect { get; set; } = "none";

    [ObservableProperty]
    public partial double ProfileMain { get; set; } = 11;

    [ObservableProperty]
    public partial double ProfileRear { get; set; } = 18;

    [ObservableProperty]
    public partial double ProfileCenter { get; set; } = 10;

    [ObservableProperty]
    public partial double ProfileSub { get; set; } = 15;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSettingsMessage))]
    public partial string SettingsMessage { get; set; } = "";

    public bool AutostartSupported => AutoStart.IsSupported;

    public bool HasSettingsMessage => !string.IsNullOrEmpty(SettingsMessage);

    [ObservableProperty]
    public partial bool IsConnected { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStatusUnavailable))]
    [NotifyPropertyChangedFor(nameof(ConnectionBrush))]
    public partial bool HasStatus { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OfflineTitle))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = "Not connected";

    public bool IsStatusUnavailable => !HasStatus;

    public string OfflineTitle => IsBusy ? "Connecting …" : "API not reachable";

    [ObservableProperty]
    public partial double MainLevel { get; set; }

    [ObservableProperty]
    public partial double RearLevel { get; set; }

    [ObservableProperty]
    public partial double CenterLevel { get; set; }

    [ObservableProperty]
    public partial double SubLevel { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MuteText))]
    public partial bool Mute { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PowerText))]
    [NotifyPropertyChangedFor(nameof(PowerButtonText))]
    public partial bool Standby { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AutoStandbyText))]
    public partial bool AutoStandby { get; set; }

    [ObservableProperty]
    public partial string CurrentInputName { get; set; } = "-";

    [ObservableProperty]
    public partial string CurrentInputLabel { get; set; } = "-";

    [ObservableProperty]
    public partial int Temperature { get; set; }

    [ObservableProperty]
    public partial int SignalStatus { get; set; }

    [ObservableProperty]
    public partial string SelectedInput { get; set; } = "3 (optical-1)";

    [ObservableProperty]
    public partial string SelectedEffect { get; set; } = "none";

    [ObservableProperty]
    public partial string RawFrame { get; set; } = "";

    [ObservableProperty]
    public partial string LastUpdate { get; set; } = "-";

    public IBrush ConnectionBrush => HasStatus ? ConnectedBrush : DisconnectedBrush;

    public bool IsHome => CurrentSection == AppSection.Home;
    public bool IsMaster => CurrentSection == AppSection.Master;
    public bool IsChannels => CurrentSection == AppSection.Channels;
    public bool IsInputEffects => CurrentSection == AppSection.InputEffects;
    public bool IsPower => CurrentSection == AppSection.Power;
    public bool IsStatus => CurrentSection == AppSection.Status;
    public bool IsSettings => CurrentSection == AppSection.Settings;
    public bool IsAbout => CurrentSection == AppSection.About;

    public string SectionTitle => CurrentSection switch
    {
        AppSection.Master => "Master Volume",
        AppSection.Channels => "Channels",
        AppSection.InputEffects => "Input & Mode",
        AppSection.Power => "Power",
        AppSection.Status => "Status & Connection",
        AppSection.Settings => "Settings",
        AppSection.About => "About",
        _ => "Z906",
    };

    public string PowerText => Standby ? "Standby" : "On";

    public string PowerButtonText => Standby ? "Turn On" : "Standby";

    public string AutoStandbyText => AutoStandby ? "On" : "Off";

    public string MuteText => Mute ? "Muted" : "Off";

    // -- Navigation --------------------------------------------------------

    [RelayCommand]
    private void Navigate(string section)
    {
        if (Enum.TryParse<AppSection>(section, ignoreCase: true, out var target))
            CurrentSection = target;
    }

    [RelayCommand]
    private void GoHome() => CurrentSection = AppSection.Home;

    [RelayCommand]
    private void SelectEffect(string effect)
    {
        if (!string.IsNullOrEmpty(effect))
            SelectedEffect = effect;
    }

    [RelayCommand]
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

        if (InputLabelToValue.TryGetValue(CurrentInputLabel, out var rawInput))
            _settings.ProfileInput = rawInput;
        _settings.ProfileEffect = SelectedEffect;
        _settings.ProfileMain = (int)Math.Round(MainLevel);
        _settings.ProfileRear = (int)Math.Round(RearLevel);
        _settings.ProfileCenter = (int)Math.Round(CenterLevel);
        _settings.ProfileSub = (int)Math.Round(SubLevel);
        _settings.ProfileEnabled = true;
        _settings.Save();

        SettingsMessage = "Startup profile updated from the current state.";
    }

    // -- Commands ----------------------------------------------------------

    [RelayCommand]
    private async Task ConnectAsync()
    {
        if (IsBusy)
            return;

        IsBusy = true;
        MarkDisconnected("Connecting …");
        try
        {
            _lifetime?.Cancel();
            _api?.Dispose();

            var api = new Z906ApiClient(ServerUrl);
            _api = api;
            ServerUrl = api.BaseUrl;

            var live = new StatusWebSocketClient(api);
            _live = live;
            live.StatusReceived += status => Dispatcher.UIThread.Post(() =>
            {
                if (!ReferenceEquals(_live, live))
                    return;
                ApplyStatus(status);
                KickStartupRoutine();
            });
            live.ConnectionChanged += up => Dispatcher.UIThread.Post(() =>
            {
                if (!ReferenceEquals(_live, live))
                    return;

                IsConnected = up;
                if (up)
                    StatusMessage = "Live connected";
                else
                    MarkDisconnected("API not reachable");
            });

            _lifetime = new CancellationTokenSource();
            var token = _lifetime.Token;

            _ = live.RunAsync(token);
            _ = TemperatureLoopAsync(token);

            using (var startupCts = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                startupCts.CancelAfter(TimeSpan.FromSeconds(6));
                ApplyStatus(await api.GetStatusAsync(startupCts.Token));
            }

            if (!IsConnected)
                StatusMessage = "Connected";

            KickStartupRoutine();
        }
        catch
        {
            MarkDisconnected("API not reachable");
        }
        finally
        {
            IsBusy = false;
        }
    }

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
        var api = _api;
        if (api is null)
            return;

        try
        {
            if (ProfileEnabled && Standby)
            {
                // Pre-mute while still in standby, so the soft power-on does not
                // fade up to the previously used level before the profile applies.
                try
                {
                    ApplyStatus(await api.SetVolumeAsync("main", 0));
                }
                catch
                {
                    // best effort – power-on below still works
                }
            }

            if (Standby)
                ApplyStatus(await api.SetPowerAsync(true));

            if (!ProfileEnabled)
                return;

            ApplyStatus(await api.SetVolumeAsync("main", 0));

            if (InputLabelToValue.TryGetValue(ProfileInput, out var input))
                ApplyStatus(await api.SetInputAsync(input));

            if (!string.IsNullOrEmpty(ProfileEffect))
                ApplyStatus(await api.SetEffectAsync(ProfileEffect));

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

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (_api is null)
        {
            await ConnectAsync();
            return;
        }

        try
        {
            ApplyStatus(await _api.GetStatusAsync());
        }
        catch (Exception ex)
        {
            StatusMessage = "Error: " + ex.Message;
        }
    }

    [RelayCommand]
    private Task PowerOnAsync() => SendAsync(api => api.SetPowerAsync(true));

    [RelayCommand]
    private Task PowerOffAsync() => SendAsync(api => api.SetPowerAsync(false));

    [RelayCommand]
    private Task TogglePowerAsync() => SendAsync(api => api.SetPowerAsync(Standby));

    private async Task SendAsync(Func<Z906ApiClient, Task<Z906Status>> action)
    {
        if (_api is null)
        {
            await ConnectAsync();
            if (_api is null)
                return;
        }

        try
        {
            ApplyStatus(await action(_api));
        }
        catch (Exception ex)
        {
            StatusMessage = "Error: " + ex.Message;
        }
    }

    // -- Property change handlers -----------------------------------------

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
        if (InputLabelToValue.TryGetValue(value, out var raw))
        {
            _settings.ProfileInput = raw;
            _settings.Save();
        }
    }

    partial void OnProfileEffectChanged(string value)
    {
        if (_suppressProfile || string.IsNullOrEmpty(value))
            return;
        _settings.ProfileEffect = value;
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

    /// <summary>
    /// Schaltet das Z906 beim Beenden best effort in Standby, sofern Auto power aktiv ist.
    /// Wird von der App beim Shutdown aufgerufen.
    /// </summary>
    public async Task ShutdownAsync()
    {
        if (!AutoPower || _api is null)
            return;

        if (Interlocked.Exchange(ref _shutdownState, 1) == 1)
            return;

        try
        {
            await _api.SetPowerAsync(false)
                .WaitAsync(TimeSpan.FromSeconds(2))
                .ConfigureAwait(false);
        }
        catch
        {
            // best effort during shutdown
        }
    }

    partial void OnMuteChanged(bool value)
    {
        if (_applyingStatus || _api is null)
            return;
        _ = SendAsync(api => api.SetMuteAsync(value));
    }

    partial void OnSelectedInputChanged(string value)
    {
        if (_suppressSelection || _applyingStatus || _api is null || string.IsNullOrEmpty(value))
            return;
        if (!InputLabelToValue.TryGetValue(value, out var raw))
            return;
        _ = SendAsync(api => api.SetInputAsync(raw));
    }

    partial void OnSelectedEffectChanged(string value)
    {
        if (_suppressSelection || _applyingStatus || _api is null || string.IsNullOrEmpty(value))
            return;
        _ = SendAsync(api => api.SetEffectAsync(value));
    }

    partial void OnMainLevelChanged(double value) => ScheduleVolume("main", value);

    partial void OnRearLevelChanged(double value) => ScheduleVolume("rear", value);

    partial void OnCenterLevelChanged(double value) => ScheduleVolume("center", value);

    partial void OnSubLevelChanged(double value) => ScheduleVolume("sub", value);

    // -- Helpers -----------------------------------------------------------

    private void MarkDisconnected(string message)
    {
        IsConnected = false;
        StatusMessage = message;
        HasStatus = false;

        _applyingStatus = true;
        try
        {
            MainLevel = 0;
            RearLevel = 0;
            CenterLevel = 0;
            SubLevel = 0;
            Mute = false;
            Standby = false;
            AutoStandby = false;
            CurrentInputName = "-";
            CurrentInputLabel = "-";
            Temperature = 0;
            SignalStatus = 0;
            RawFrame = "";
            LastUpdate = "-";
        }
        finally
        {
            _applyingStatus = false;
        }
    }

    private void ScheduleVolume(string channel, double value)
    {
        if (_applyingStatus || _api is null)
            return;

        if (_volumeDebounce.TryGetValue(channel, out var previous))
            previous.Cancel();

        var cts = new CancellationTokenSource();
        _volumeDebounce[channel] = cts;
        _ = SendVolumeDebouncedAsync(channel, (int)Math.Round(value), cts.Token);
    }

    private async Task SendVolumeDebouncedAsync(string channel, int level, CancellationToken ct)
    {
        try
        {
            await Task.Delay(140, ct);
            var status = await _api!.SetVolumeAsync(channel, level, ct);
            Dispatcher.UIThread.Post(() => ApplyStatus(status, updateSelections: false));
        }
        catch (OperationCanceledException)
        {
            // durch einen neueren Slider-Wert ersetzt
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() => StatusMessage = "Error: " + ex.Message);
        }
    }

    private async Task TemperatureLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (_api is not null)
                {
                    var temperature = await _api.GetTemperatureAsync(ct);
                    Dispatcher.UIThread.Post(() => Temperature = temperature);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // ignorieren, nächster Versuch
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void ApplyStatus(Z906Status status, bool updateSelections = true)
    {
        _applyingStatus = true;
        try
        {
            HasStatus = true;
            MainLevel = status.MainLevel;
            RearLevel = status.RearLevel;
            CenterLevel = status.CenterLevel;
            SubLevel = status.SubLevel;
            Mute = status.Mute;
            Standby = status.Standby;
            AutoStandby = status.AutoStandby;
            CurrentInputName = status.CurrentInputName;
            CurrentInputLabel = InputValueToLabel.TryGetValue(status.CurrentInputName, out var label)
                ? label
                : status.CurrentInputName;
            SignalStatus = status.SignalStatus;
            RawFrame = status.RawFrame;
            LastUpdate = DateTime.Now.ToString("HH:mm:ss");

            if (updateSelections)
            {
                _suppressSelection = true;
                SelectedInput = CurrentInputLabel;
                if (status.Effects.TryGetValue(EffectKeyFor(status.CurrentInputName), out var effect))
                    SelectedEffect = effect;
                _suppressSelection = false;
            }
        }
        finally
        {
            _applyingStatus = false;
        }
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
        return asm.GetName().Version?.ToString(3) ?? "0.1.0";
    }

    private static string EffectKeyFor(string inputName) => inputName switch
    {
        "trs-5.1" => "input_1",
        "rca-2.0" => "input_2",
        "optical-1" => "input_3",
        "optical-2" => "input_4",
        "coaxial" => "input_5",
        "aux" => "aux",
        _ => "aux",
    };
}
