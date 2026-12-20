using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Z906.Shared.Models;

/// <summary>Status-Snapshot der Z906-API (snake_case im JSON).</summary>
public sealed class Z906Status
{
    public int MainLevel { get; set; }
    public int RearLevel { get; set; }
    public int CenterLevel { get; set; }
    public int SubLevel { get; set; }
    public int CurrentInput { get; set; }
    public string CurrentInputName { get; set; } = "";
    public bool Mute { get; set; }
    public Dictionary<string, string> Effects { get; set; } = new();
    public int SignalStatus { get; set; }
    public bool Standby { get; set; }
    public bool AutoStandby { get; set; }
    public string RawFrame { get; set; } = "";
}

/// <summary>Hülle für WebSocket-Nachrichten: {"type": "...", "data": {...}}.</summary>
public sealed class StatusEnvelope
{
    public string? Type { get; set; }
    public Z906Status? Data { get; set; }
    public string? Message { get; set; }
}

public sealed class TempResponse
{
    public int Temperature { get; set; }
}

public sealed class VersionResponse
{
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
}

public sealed class PowerRequest
{
    public bool On { get; set; }
}

public sealed class MuteRequest
{
    public bool On { get; set; }
}

public sealed class InputRequest
{
    public string Input { get; set; } = "";
}

public sealed class EffectRequest
{
    public string Effect { get; set; } = "";
}

public sealed class VolumeRequest
{
    public string Channel { get; set; } = "";
    public int Level { get; set; }
}

public sealed class ServerUrlRequest
{
    public string ServerUrl { get; set; } = "";
}

public sealed class ServerUrlResponse
{
    public string ServerUrl { get; set; } = "";
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(Z906Status))]
[JsonSerializable(typeof(StatusEnvelope))]
[JsonSerializable(typeof(TempResponse))]
[JsonSerializable(typeof(VersionResponse))]
[JsonSerializable(typeof(PowerRequest))]
[JsonSerializable(typeof(MuteRequest))]
[JsonSerializable(typeof(InputRequest))]
[JsonSerializable(typeof(EffectRequest))]
[JsonSerializable(typeof(VolumeRequest))]
[JsonSerializable(typeof(ServerUrlRequest))]
[JsonSerializable(typeof(ServerUrlResponse))]
public partial class Z906JsonContext : JsonSerializerContext;
