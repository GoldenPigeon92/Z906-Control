using System;
using System.Threading;
using System.Threading.Tasks;
using Z906.Shared.Models;

namespace Z906.Shared.Services;

public sealed class HttpBackend : IZ906Backend
{
    private readonly Z906ApiClient _api;
    private readonly StatusWebSocketClient _live;

    public event Action<Z906Status>? StatusReceived;
    public event Action<bool>? ConnectionChanged;
    public event Action<string>? ErrorReceived { add { } remove { } }

    public HttpBackend(string serverUrl)
    {
        _api = new Z906ApiClient(serverUrl);
        _live = new StatusWebSocketClient(_api);
        _live.StatusReceived += status => StatusReceived?.Invoke(status);
        _live.ConnectionChanged += up => ConnectionChanged?.Invoke(up);
    }

    public string BaseUrl => _api.BaseUrl;

    public Task StartAsync(CancellationToken ct) => _live.RunAsync(ct);

    public Task<Z906Status> GetStatusAsync(CancellationToken ct = default)
        => _api.GetStatusAsync(ct);

    public Task<int> GetTemperatureAsync(CancellationToken ct = default)
        => _api.GetTemperatureAsync(ct);

    public async Task<string> GetVersionAsync(CancellationToken ct = default)
    {
        var info = await _api.GetVersionAsync(ct);
        return info.Version ?? "";
    }

    public Task<Z906Status> SetPowerAsync(bool on, CancellationToken ct = default)
        => _api.SetPowerAsync(on, ct);

    public Task<Z906Status> SetMuteAsync(bool on, CancellationToken ct = default)
        => _api.SetMuteAsync(on, ct);

    public Task<Z906Status> SetInputAsync(string input, CancellationToken ct = default)
        => _api.SetInputAsync(input, ct);

    public Task<Z906Status> SetEffectAsync(string effect, CancellationToken ct = default)
        => _api.SetEffectAsync(effect, ct);

    public Task<Z906Status> SetVolumeAsync(string channel, int level, CancellationToken ct = default)
        => _api.SetVolumeAsync(channel, level, ct);

    public void Dispose() => _api.Dispose();
}
