using System.Collections.Generic;
using System.Text.Json;

namespace Z906.Desktop.Models;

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

public static class Z906Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
    };
}
