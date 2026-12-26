using System;
using System.Threading;
using System.Threading.Tasks;
using Z906.Shared.Models;

namespace Z906.Shared.Services;

public interface IZ906Backend : IDisposable
{
    event Action<Z906Status>? StatusReceived;
    event Action<bool>? ConnectionChanged;
    event Action<string>? ErrorReceived;

    Task StartAsync(CancellationToken ct);
    Task<Z906Status> GetStatusAsync(CancellationToken ct = default);
    Task<int> GetTemperatureAsync(CancellationToken ct = default);
    Task<string> GetVersionAsync(CancellationToken ct = default);
    Task<Z906Status> SetPowerAsync(bool on, CancellationToken ct = default);
    Task<Z906Status> SetMuteAsync(bool on, CancellationToken ct = default);
    Task<Z906Status> SetInputAsync(string input, CancellationToken ct = default);
    Task<Z906Status> SetEffectAsync(string effect, CancellationToken ct = default);
    Task<Z906Status> SetVolumeAsync(string channel, int level, CancellationToken ct = default);
}
