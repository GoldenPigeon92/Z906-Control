using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Z906.Shared.Models;
using Z906.Shared.Services;

namespace Z906.Shared.ViewModels;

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

public enum HomeLayout
{
    Remote,
    Dashboard,
}

public partial class MainViewModel : ObservableObject
{
    private static readonly IBrush ConnectedBrush = new SolidColorBrush(Color.Parse("#3ECF8E"));
    private static readonly IBrush DisconnectedBrush = new SolidColorBrush(Color.Parse("#E5534B"));
    private static readonly ITransform SettingsIconClosed = TransformOperations.Parse("rotate(0deg)");
    private static readonly ITransform SettingsIconOpen = TransformOperations.Parse("rotate(30deg)");
    private static readonly TimeSpan VolumeSendDelay = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan VolumeStatusHold = TimeSpan.FromMilliseconds(350);

    private static readonly (string Label, string Value)[] InputOptions =
    {
        ("TRS 5.1", "trs-5.1"),
        ("RCA Stereo", "rca-2.0"),
        ("Optical 1", "optical-1"),
        ("Optical 2", "optical-2"),
        ("Coaxial", "coaxial"),
        ("AUX", "aux"),
    };

    private static readonly (string Label, string Value)[] EffectOptions =
    {
        ("3D", "3d"),
        ("2.1", "2.1"),
        ("4.1", "4.1"),
        ("Direct", "none"),
    };

    private static readonly Dictionary<string, string> InputLabelToValue =
        InputOptions.ToDictionary(o => o.Label, o => o.Value);

    private static readonly Dictionary<string, string> InputValueToLabel =
        InputOptions.ToDictionary(o => o.Value, o => o.Label);

    private static readonly Dictionary<string, string> EffectLabelToValue =
        EffectOptions.ToDictionary(o => o.Label, o => o.Value);

    private static readonly Dictionary<string, string> EffectValueToLabel =
        EffectOptions.ToDictionary(o => o.Value, o => o.Label);

    private readonly Dictionary<string, CancellationTokenSource> _volumeDebounce = new();
    private readonly Dictionary<string, PendingVolume> _pendingVolumes = new();
    private readonly IServerUrlStore? _serverUrlStore;
    private IZ906Backend? _backend;
    private CancellationTokenSource? _lifetime;
    private bool _applyingStatus;
    private bool _started;
    private bool _suppressSelection;

    public MainViewModel(IServerUrlStore? serverUrlStore = null)
    {
        _serverUrlStore = serverUrlStore;
    }

    public string[] AvailableInputs { get; } = InputOptions.Select(o => o.Label).ToArray();

    public string[] AvailableEffects { get; } = EffectOptions.Select(o => o.Label).ToArray();

    public ICommand? OpenHostedCommand { get; set; }

    public Control? HostedView { get; set; }

    public bool HasHostedView => HostedView is not null;

    public bool HasHostedSettings => HostedView is not null && OpenHostedCommand is not null;

    public string AppVersion { get; } = ReadVersion();

    public string AppDescription { get; } =
        "Remote control for the Logitech Z906: volume, inputs, sound modes and power – " +
        "via Raspberry Pi (HTTP/WebSocket) or directly over USB serial (COM).";

    private static string ReadVersion()
    {
        var asm = typeof(MainViewModel).Assembly;
        var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrEmpty(info))
        {
            var plus = info.IndexOf('+');
            return plus >= 0 ? info[..plus] : info;
        }
        return asm.GetName().Version?.ToString(3) ?? "1.2.1";
    }

    protected IZ906Backend? Api => _backend;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHome))]
    [NotifyPropertyChangedFor(nameof(IsMaster))]
    [NotifyPropertyChangedFor(nameof(IsChannels))]
    [NotifyPropertyChangedFor(nameof(IsInputEffects))]
    [NotifyPropertyChangedFor(nameof(IsPower))]
    [NotifyPropertyChangedFor(nameof(IsStatus))]
    [NotifyPropertyChangedFor(nameof(IsSettings))]
    [NotifyPropertyChangedFor(nameof(IsAbout))]
    [NotifyPropertyChangedFor(nameof(IsHostedSection))]
    [NotifyPropertyChangedFor(nameof(SectionTitle))]
    [NotifyPropertyChangedFor(nameof(SettingsIconTransform))]
    public partial AppSection CurrentSection { get; set; } = AppSection.Home;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRemoteLayout))]
    [NotifyPropertyChangedFor(nameof(IsDashboardLayout))]
    [NotifyPropertyChangedFor(nameof(HomeLayoutLabel))]
    [NotifyPropertyChangedFor(nameof(NextLayoutLabel))]
    [NotifyPropertyChangedFor(nameof(IsRemoteConnected))]
    [NotifyPropertyChangedFor(nameof(IsDashboardConnected))]
    public partial HomeLayout CurrentLayout { get; set; } = HomeLayout.Remote;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectionTarget))]
    [NotifyPropertyChangedFor(nameof(ShowServerUrlEditor))]
    [NotifyPropertyChangedFor(nameof(ShowServerUrlActions))]
    public partial string ServerUrl { get; set; } = "http://192.168.0.75:8086";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowServerUrlEditor))]
    [NotifyPropertyChangedFor(nameof(ShowServerUrlActions))]
    public partial bool IsEditingServerUrl { get; set; }

    [ObservableProperty] public partial bool IsConnected { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStatusUnavailable))]
    [NotifyPropertyChangedFor(nameof(ConnectionBrush))]
    [NotifyPropertyChangedFor(nameof(IsRemoteConnected))]
    [NotifyPropertyChangedFor(nameof(IsDashboardConnected))]
    public partial bool HasStatus { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OfflineTitle))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty] public partial string StatusMessage { get; set; } = "Not connected";

    [ObservableProperty] public partial double MainLevel { get; set; }

    [ObservableProperty] public partial double RearLevel { get; set; }

    [ObservableProperty] public partial double CenterLevel { get; set; }

    [ObservableProperty] public partial double SubLevel { get; set; }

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

    [ObservableProperty] public partial string CurrentInputName { get; set; } = "-";

    [ObservableProperty] public partial string CurrentInputLabel { get; set; } = "-";

    [ObservableProperty] public partial int Temperature { get; set; }

    [ObservableProperty] public partial int SignalStatus { get; set; }

    [ObservableProperty] public partial string SelectedInput { get; set; } = "Optical 1";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedEffectLabel))]
    [NotifyPropertyChangedFor(nameof(IsEffect3D))]
    [NotifyPropertyChangedFor(nameof(IsEffect21))]
    [NotifyPropertyChangedFor(nameof(IsEffect41))]
    [NotifyPropertyChangedFor(nameof(IsEffectNone))]
    public partial string SelectedEffect { get; set; } = "Direct";

    [ObservableProperty] public partial string RawFrame { get; set; } = "";

    [ObservableProperty] public partial string LastUpdate { get; set; } = "-";

    [ObservableProperty] public partial string ServerVersion { get; set; } = "-";

    public IBrush ConnectionBrush => HasStatus ? ConnectedBrush : DisconnectedBrush;

    public string SelectedEffectLabel =>
        EffectValueToLabel.TryGetValue(SelectedEffect, out var label) ? label : SelectedEffect;

    public bool IsStatusUnavailable => !HasStatus;

    public string OfflineTitle => IsBusy ? "Connecting …" : ConnectionErrorMessage;

    public virtual bool IsHttpConnection => true;

    public virtual string ConnectionDisplayName => "Pi (HTTP)";

    public virtual string ConnectionTarget => ServerUrl;

    public virtual string OfflineHint => "No data from the backend. Check that the Raspberry Pi is powered on and reachable at the configured URL, then reconnect.";

    public bool ShowServerUrlEditor => IsHttpConnection && IsEditingServerUrl;

    public bool ShowServerUrlActions => IsHttpConnection && !IsEditingServerUrl;

    public bool IsHome => CurrentSection == AppSection.Home;
    public bool IsMaster => CurrentSection == AppSection.Master;
    public bool IsChannels => CurrentSection == AppSection.Channels;
    public bool IsInputEffects => CurrentSection == AppSection.InputEffects;
    public bool IsPower => CurrentSection == AppSection.Power;
    public bool IsStatus => CurrentSection == AppSection.Status;
    public bool IsSettings => CurrentSection == AppSection.Settings;
    public bool IsAbout => CurrentSection == AppSection.About;
    public bool IsHostedSection => CurrentSection is AppSection.Settings or AppSection.About;
    public bool IsRemoteLayout => CurrentLayout == HomeLayout.Remote;
    public bool IsDashboardLayout => CurrentLayout == HomeLayout.Dashboard;
    public bool IsRemoteConnected => IsRemoteLayout && HasStatus;
    public bool IsDashboardConnected => IsDashboardLayout && HasStatus;
    public string HomeLayoutLabel => CurrentLayout == HomeLayout.Remote ? "Remote" : "Dashboard";
    public string NextLayoutLabel => CurrentLayout == HomeLayout.Remote ? "Dashboard" : "Remote";
    public bool IsEffect3D => SelectedEffect == "3D";
    public bool IsEffect21 => SelectedEffect == "2.1";
    public bool IsEffect41 => SelectedEffect == "4.1";
    public bool IsEffectNone => SelectedEffect == "Direct";

    public ITransform SettingsIconTransform => IsSettings ? SettingsIconOpen : SettingsIconClosed;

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

    public void Start()
    {
        if (_started || Design.IsDesignMode)
            return;

        _started = true;
        _ = StartAsync();
    }

    private async Task StartAsync()
    {
        if (_serverUrlStore is not null)
        {
            try
            {
                var saved = await _serverUrlStore.LoadAsync();
                if (!string.IsNullOrWhiteSpace(saved))
                    ServerUrl = Z906ApiClient.Normalize(saved);
            }
            catch
            {
            }
        }

        await ConnectAsync();
    }

    [RelayCommand]
    private void Navigate(string section)
    {
        if (Enum.TryParse<AppSection>(section, ignoreCase: true, out var target))
            CurrentSection = target;
    }

    [RelayCommand]
    private void GoHome() => CurrentSection = AppSection.Home;

    [RelayCommand]
    private void ToggleLayout()
    {
        CurrentLayout = CurrentLayout == HomeLayout.Remote ? HomeLayout.Dashboard : HomeLayout.Remote;
        OnLayoutChanged(CurrentLayout);
    }

    [RelayCommand]
    private void ToggleServerUrlEditor() => IsEditingServerUrl = !IsEditingServerUrl;

    [RelayCommand]
    private void SelectEffect(string effect)
    {
        if (string.IsNullOrEmpty(effect))
            return;
        SelectedEffect = EffectValueToLabel.TryGetValue(effect, out var label) ? label : effect;
    }

    protected virtual IZ906Backend? CreateBackend() => new HttpBackend(Z906ApiClient.Normalize(ServerUrl));

    protected virtual string ConnectionErrorMessage => "API not reachable";

    protected Task ReconnectAsync() => ConnectAsync();

    protected void DisposeBackend()
    {
        _lifetime?.Cancel();
        _backend?.Dispose();
        _backend = null;
    }

    [RelayCommand]
    private async Task ConnectAsync()
    {
        if (IsBusy)
            return;

        IsBusy = true;
        IsEditingServerUrl = false;
        MarkDisconnected("Connecting …");
        try
        {
            _lifetime?.Cancel();
            _backend?.Dispose();
            _backend = null;

            var backend = CreateBackend();
            if (backend is null)
            {
                MarkDisconnected(ConnectionErrorMessage);
                return;
            }

            _backend = backend;
            if (backend is HttpBackend http)
            {
                ServerUrl = http.BaseUrl;
                if (_serverUrlStore is not null)
                {
                    try
                    {
                        await _serverUrlStore.SaveAsync(ServerUrl);
                    }
                    catch
                    {
                    }
                }
            }

            backend.StatusReceived += status => Dispatcher.UIThread.Post(() =>
            {
                if (!ReferenceEquals(_backend, backend))
                    return;
                ApplyStatus(status);
            });
            backend.ConnectionChanged += up => Dispatcher.UIThread.Post(() =>
            {
                if (!ReferenceEquals(_backend, backend))
                    return;

                IsConnected = up;
                if (up)
                    StatusMessage = "Live connected";
                else
                    MarkDisconnected(ConnectionErrorMessage);
            });
            backend.ErrorReceived += message => Dispatcher.UIThread.Post(() =>
            {
                if (ReferenceEquals(_backend, backend))
                    StatusMessage = "Error: " + message;
            });

            _lifetime = new CancellationTokenSource();
            var token = _lifetime.Token;

            _ = backend.StartAsync(token);
            _ = TemperatureLoopAsync(token);

            using (var versionCts = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                versionCts.CancelAfter(TimeSpan.FromSeconds(2));
                try
                {
                    var version = await backend.GetVersionAsync(versionCts.Token);
                    ServerVersion = string.IsNullOrWhiteSpace(version) ? "-" : version;
                }
                catch
                {
                    ServerVersion = "unknown";
                }
            }

            using (var startupCts = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                startupCts.CancelAfter(TimeSpan.FromSeconds(6));
                ApplyStatus(await backend.GetStatusAsync(startupCts.Token));
            }

            if (!IsConnected)
                StatusMessage = "Connected";
        }
        catch
        {
            MarkDisconnected(ConnectionErrorMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (_backend is null)
        {
            await ConnectAsync();
            return;
        }

        try
        {
            ApplyStatus(await _backend.GetStatusAsync());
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

    [RelayCommand]
    private Task VolumeUpAsync() => SetMainLevelAsync(MainLevel + 1);

    [RelayCommand]
    private Task VolumeDownAsync() => SetMainLevelAsync(MainLevel - 1);

    [RelayCommand]
    private Task NextInputAsync() => CycleInputAsync(1);

    [RelayCommand]
    private Task PreviousInputAsync() => CycleInputAsync(-1);

    private async Task SendAsync(Func<IZ906Backend, Task<Z906Status>> action)
    {
        if (_backend is null)
        {
            await ConnectAsync();
            if (_backend is null)
                return;
        }

        try
        {
            ApplyStatus(await action(_backend));
        }
        catch (Exception ex)
        {
            StatusMessage = "Error: " + ex.Message;
        }
    }

    private async Task SetMainLevelAsync(double level)
    {
        if (_backend is null)
        {
            await ConnectAsync();
            if (_backend is null)
                return;
        }

        var next = (int)Math.Clamp(Math.Round(level), 0, 43);
        MainLevel = next;
        try
        {
            ApplyStatus(await _backend.SetVolumeAsync("main", next), updateSelections: false);
        }
        catch (Exception ex)
        {
            StatusMessage = "Error: " + ex.Message;
        }
    }

    private Task CycleInputAsync(int direction)
    {
        var current = InputLabelToValue.TryGetValue(SelectedInput, out var value)
            ? value
            : CurrentInputName;
        var index = Array.FindIndex(InputOptions, option => option.Value == current);
        if (index < 0)
            index = 0;

        var nextIndex = (index + direction + InputOptions.Length) % InputOptions.Length;
        var next = InputOptions[nextIndex];
        SelectedInput = next.Label;
        return SendAsync(api => api.SetInputAsync(next.Value));
    }

    partial void OnMuteChanged(bool value)
    {
        if (_applyingStatus || _backend is null)
            return;
        _ = SendAsync(api => api.SetMuteAsync(value));
    }

    partial void OnSelectedInputChanged(string value)
    {
        if (_suppressSelection || _applyingStatus || _backend is null || string.IsNullOrEmpty(value))
            return;
        if (!InputLabelToValue.TryGetValue(value, out var raw))
            return;
        _ = SendAsync(api => api.SetInputAsync(raw));
    }

    partial void OnSelectedEffectChanged(string value)
    {
        if (_suppressSelection || _applyingStatus || _backend is null || string.IsNullOrEmpty(value))
            return;
        if (!EffectLabelToValue.TryGetValue(value, out var raw))
            return;
        _ = SendAsync(api => api.SetEffectAsync(raw));
    }

    partial void OnMainLevelChanged(double value) => ScheduleVolume("main", value);
    partial void OnRearLevelChanged(double value) => ScheduleVolume("rear", value);
    partial void OnCenterLevelChanged(double value) => ScheduleVolume("center", value);
    partial void OnSubLevelChanged(double value) => ScheduleVolume("sub", value);

    private void MarkDisconnected(string message)
    {
        IsConnected = false;
        StatusMessage = message;
        HasStatus = false;

        foreach (var cts in _volumeDebounce.Values)
            cts.Cancel();
        _volumeDebounce.Clear();
        _pendingVolumes.Clear();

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
        if (_applyingStatus || _backend is null)
            return;

        var pending = new PendingVolume((int)Math.Round(value));
        _pendingVolumes[channel] = pending;

        if (_volumeDebounce.TryGetValue(channel, out var previous))
            previous.Cancel();

        var cts = new CancellationTokenSource();
        _volumeDebounce[channel] = cts;
        _ = SendVolumeDebouncedAsync(channel, pending, cts.Token);
    }

    private async Task SendVolumeDebouncedAsync(string channel, PendingVolume pending, CancellationToken ct)
    {
        try
        {
            await Task.Delay(VolumeSendDelay, ct);
            if (_backend is null)
                return;

            var status = await _backend.SetVolumeAsync(channel, pending.Level, ct);
            Dispatcher.UIThread.Post(() =>
            {
                if (!ct.IsCancellationRequested)
                    ApplyStatus(status, updateSelections: false);
            });

            await Task.Delay(VolumeStatusHold, ct);
            Dispatcher.UIThread.Post(() => ClearPendingVolume(channel, pending));
        }
        catch (OperationCanceledException)
        {
            Dispatcher.UIThread.Post(() => ClearPendingVolume(channel, pending));
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                ClearPendingVolume(channel, pending);
                StatusMessage = "Error: " + ex.Message;
            });
        }
    }

    private void ClearPendingVolume(string channel, PendingVolume pending)
    {
        if (_pendingVolumes.TryGetValue(channel, out var current) && ReferenceEquals(current, pending))
            _pendingVolumes.Remove(channel);
    }

    private async Task TemperatureLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (_backend is not null)
                {
                    var temperature = await _backend.GetTemperatureAsync(ct);
                    Dispatcher.UIThread.Post(() => Temperature = temperature);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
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

    protected void ApplyStatus(Z906Status status, bool updateSelections = true)
    {
        _applyingStatus = true;
        try
        {
            HasStatus = true;
            if (!_pendingVolumes.ContainsKey("main"))
                MainLevel = status.MainLevel;
            if (!_pendingVolumes.ContainsKey("rear"))
                RearLevel = status.RearLevel;
            if (!_pendingVolumes.ContainsKey("center"))
                CenterLevel = status.CenterLevel;
            if (!_pendingVolumes.ContainsKey("sub"))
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
                    SelectedEffect = EffectValueToLabel.TryGetValue(effect, out var effectLabel) ? effectLabel : effect;
                _suppressSelection = false;
            }
        }
        finally
        {
            _applyingStatus = false;
        }

        OnStatusApplied(status);
    }

    protected static bool TryGetInputValue(string label, out string value)
        => InputLabelToValue.TryGetValue(label, out value!);

    protected static bool TryGetInputLabel(string value, out string label)
        => InputValueToLabel.TryGetValue(value, out label!);

    protected static bool TryGetEffectValue(string label, out string value)
        => EffectLabelToValue.TryGetValue(label, out value!);

    protected static bool TryGetEffectLabel(string value, out string label)
        => EffectValueToLabel.TryGetValue(value, out label!);

    protected virtual void OnStatusApplied(Z906Status status)
    {
    }

    protected virtual void OnLayoutChanged(HomeLayout layout)
    {
    }

    public virtual Task ShutdownAsync() => Task.CompletedTask;

    private sealed class PendingVolume
    {
        public PendingVolume(int level) => Level = level;

        public int Level { get; }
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
