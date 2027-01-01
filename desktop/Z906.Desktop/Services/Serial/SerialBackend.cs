using System;
using System.Threading;
using System.Threading.Tasks;
using Z906.Shared.Models;
using Z906.Shared.Services;

namespace Z906.Desktop.Services.Serial;

public sealed class SerialBackend : IZ906Backend
{
    private readonly Z906SerialController _controller;
    private readonly string _version;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CancellationTokenSource? _pollCts;
    private Task? _pollTask;
    private bool _connected;

    public event Action<Z906Status>? StatusReceived;
    public event Action<bool>? ConnectionChanged;
    public event Action<string>? ErrorReceived;

    public SerialBackend(string port, string version)
    {
        _controller = new Z906SerialController(new Z906SerialClient(port));
        _version = version;
    }

    public Task StartAsync(CancellationToken ct)
    {
        _pollCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token = _pollCts.Token;
        _pollTask = Task.Run(() => PollLoopAsync(token), ct);
        return Task.CompletedTask;
    }

    private async Task PollLoopAsync(CancellationToken ct)
    {
        bool opened = false;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await _gate.WaitAsync(ct);
                try
                {
                    if (!opened)
                    {
                        _controller.Client.Open();
                        _controller.EnsureAudio();
                        opened = true;
                    }

                    var status = _controller.Refresh();
                    if (!_connected)
                    {
                        _connected = true;
                        ConnectionChanged?.Invoke(true);
                    }

                    StatusReceived?.Invoke(status);
                }
                finally
                {
                    _gate.Release();
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                opened = false;
                try
                {
                    _controller.Client.Close();
                }
                catch
                {
                }

                if (_connected)
                {
                    _connected = false;
                    ConnectionChanged?.Invoke(false);
                }

                ErrorReceived?.Invoke(ex is UnauthorizedAccessException
                    ? $"Access to {_controller.Client.Device} denied ({ex.Message}). Reconnect the USB cable or restart the USB device."
                    : ex.Message);
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public Task<Z906Status> GetStatusAsync(CancellationToken ct = default)
        => RunAsync(_controller.Refresh, ct);

    public Task<int> GetTemperatureAsync(CancellationToken ct = default)
        => Task.Run(async () =>
        {
            await _gate.WaitAsync(ct);
            try
            {
                return _controller.Temperature();
            }
            finally
            {
                _gate.Release();
            }
        }, ct);

    public Task<string> GetVersionAsync(CancellationToken ct = default)
        => Task.FromResult(_version);

    public Task<Z906Status> SetPowerAsync(bool on, CancellationToken ct = default)
        => RunAsync(() => _controller.SetPower(on), ct);

    public Task<Z906Status> SetMuteAsync(bool on, CancellationToken ct = default)
        => RunAsync(() => _controller.SetMute(on), ct);

    public Task<Z906Status> SetInputAsync(string input, CancellationToken ct = default)
        => RunAsync(() => _controller.SetInput(input), ct);

    public Task<Z906Status> SetEffectAsync(string effect, CancellationToken ct = default)
        => RunAsync(() => _controller.SetEffect(effect), ct);

    public Task<Z906Status> SetVolumeAsync(string channel, int level, CancellationToken ct = default)
        => RunAsync(() => _controller.SetVolume(channel, level), ct);

    private Task<Z906Status> RunAsync(Func<Z906Status> operation, CancellationToken ct = default)
        => Task.Run(async () =>
        {
            await _gate.WaitAsync(ct);
            try
            {
                var status = operation();
                if (!_connected)
                {
                    _connected = true;
                    ConnectionChanged?.Invoke(true);
                }

                StatusReceived?.Invoke(status);
                return status;
            }
            finally
            {
                _gate.Release();
            }
        }, ct);

    public void Dispose()
    {
        _pollCts?.Cancel();
        try
        {
            _pollTask?.Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
        }

        try
        {
            if (_gate.Wait(TimeSpan.FromSeconds(2)))
            {
                try
                {
                    _controller.Shutdown();
                }
                finally
                {
                    _gate.Release();
                }
            }
        }
        catch
        {
        }

        try
        {
            _controller.Client.Close();
        }
        catch
        {
        }

        _pollCts?.Dispose();
        _gate.Dispose();
    }
}
