using System;
using System.Threading;
using Z906.Shared.Models;

namespace Z906.Desktop.Services.Serial;

public sealed class Z906SerialController
{
    private readonly Z906SerialClient _client;
    private readonly object _lock = new();
    private Z906Status? _cached;
    private bool _muted;
    private int? _savedMain;

    public Z906SerialController(Z906SerialClient client) => _client = client;

    public Z906SerialClient Client => _client;

    public Z906Status? LastStatus
    {
        get { lock (_lock) return _cached; }
    }

    public Z906Status Refresh()
    {
        lock (_lock)
        {
            var status = _client.FetchStatus();
            status.Mute = _muted;
            _cached = status;
            return status;
        }
    }

    public int Temperature() => _client.MainTemp();

    private byte CurrentEffectCommand(Z906Status? status = null)
    {
        status ??= _cached ?? _client.FetchStatus();
        string key = Z906Protocol.EffectKeyByInput.TryGetValue(status.CurrentInput, out var k) ? k : "input_1";
        status.Effects.TryGetValue(key, out var name);
        int effectId = name is not null && TryGetEffectId(name, out var id) ? id : Z906Protocol.EffectNo;
        return Z906Protocol.EffectCommands[effectId];
    }

    private static bool TryGetEffectId(string name, out int id)
    {
        foreach (var pair in Z906Protocol.EffectAliases)
        {
            if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                id = pair.Value;
                return true;
            }
        }

        id = Z906Protocol.EffectNo;
        return false;
    }

    private Z906Status RefreshRetry(int attempts = 6, int delayMs = 400)
    {
        Exception? last = null;
        for (int i = 0; i < attempts; i++)
        {
            try
            {
                return Refresh();
            }
            catch (Exception ex)
            {
                last = ex;
                Thread.Sleep(delayMs);
            }
        }

        throw last ?? new Z906Exception("Z906 did not respond after wake");
    }

    public void EnsureAudio()
    {
        lock (_lock)
        {
            try
            {
                _client.SendCommand(CurrentEffectCommand());
            }
            catch
            {
            }
        }
    }

    private void FadeInLevel(int target)
    {
        if (target <= 0)
            return;

        int step = Math.Max(1, target / 3);
        int level = 0;
        while (level < target)
        {
            level = Math.Min(target, level + step);
            _client.SetLevel(Z906Protocol.StatusMainLevel, level);
            Thread.Sleep(50);
        }
    }

    public Z906Status SetPower(bool on)
    {
        lock (_lock)
        {
            if (!on)
            {
                _client.PowerOff();
                return Refresh();
            }

            var status = _client.FetchStatus();
            byte effect = CurrentEffectCommand(status);
            int restore = _muted ? 0 : status.MainLevel;

            if (restore > 0)
            {
                try
                {
                    _client.SetLevel(Z906Protocol.StatusMainLevel, 0);
                    Thread.Sleep(50);
                }
                catch
                {
                }
            }

            _client.PowerOn(effect);
            RefreshRetry();

            if (restore > 0)
            {
                try
                {
                    _client.SetLevel(Z906Protocol.StatusMainLevel, 0);
                }
                catch
                {
                }
            }

            Thread.Sleep(350);

            try
            {
                _client.SendCommand(effect);
            }
            catch
            {
            }

            FadeInLevel(restore);
            return Refresh();
        }
    }

    public Z906Status SetMute(bool on)
    {
        lock (_lock)
        {
            if (on && !_muted)
            {
                var current = _cached ?? _client.FetchStatus();
                _savedMain = current.MainLevel > 0 ? current.MainLevel : Z906Protocol.FallbackMain;
                _client.SetLevel(Z906Protocol.StatusMainLevel, 0);
                _muted = true;
            }
            else if (!on && _muted)
            {
                int restore = _savedMain ?? Z906Protocol.FallbackMain;
                _client.SetLevel(Z906Protocol.StatusMainLevel, restore);
                _savedMain = null;
                _muted = false;
            }

            return Refresh();
        }
    }

    public Z906Status SetInput(string name)
    {
        var key = (name ?? "").Trim();
        if (!Z906Protocol.InputAliases.TryGetValue(key, out int input))
            throw new Z906Exception($"unknown input '{name}'");
        byte command = Z906Protocol.InputCommands[input];

        lock (_lock)
        {
            _client.SendCommand(command);
            return Refresh();
        }
    }

    public Z906Status SetEffect(string name)
    {
        byte command = Z906Protocol.EffectCommands[Z906Protocol.ParseEffect(name)];
        lock (_lock)
        {
            _client.SendCommand(command);
            return Refresh();
        }
    }

    public Z906Status SetVolume(string channel, int level)
    {
        string name = Z906Protocol.ParseChannel(channel);
        int offset = Z906Protocol.Channels[name].Offset;

        lock (_lock)
        {
            if (name == "main" && _muted && level > 0)
            {
                _muted = false;
                _savedMain = null;
            }

            _client.SetLevel(offset, level);
            return Refresh();
        }
    }

    public void Shutdown()
    {
        lock (_lock)
        {
            if (_muted)
            {
                try
                {
                    _client.SetLevel(Z906Protocol.StatusMainLevel, _savedMain ?? Z906Protocol.FallbackMain);
                }
                catch
                {
                }

                _muted = false;
                _savedMain = null;
            }

            try
            {
                _client.SaveSettings();
            }
            catch
            {
            }
        }
    }
}
