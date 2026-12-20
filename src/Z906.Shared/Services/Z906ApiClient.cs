using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using Z906.Shared.Models;

namespace Z906.Shared.Services;

/// <summary>Dünner HTTP-Client für die Z906-REST-API.</summary>
public sealed class Z906ApiClient : IDisposable
{
    private readonly HttpClient _http;

    public string BaseUrl { get; }

    public Z906ApiClient(string baseUrl)
    {
        BaseUrl = Normalize(baseUrl);
        _http = new HttpClient
        {
            BaseAddress = new Uri(BaseUrl),
            Timeout = TimeSpan.FromSeconds(6),
        };
    }

    public static string Normalize(string url)
    {
        url = (url ?? string.Empty).Trim();
        if (url.Length == 0)
            url = "http://192.168.0.75:8086";
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            url = "http://" + url;
        return url.TrimEnd('/');
    }

    public Uri StatusSocketUri
    {
        get
        {
            var builder = new UriBuilder(BaseUrl)
            {
                Scheme = new Uri(BaseUrl).Scheme == "https" ? "wss" : "ws",
                Path = "/ws/status",
            };
            return builder.Uri;
        }
    }

    public async Task<Z906Status> GetStatusAsync(CancellationToken ct = default)
        => await _http.GetFromJsonAsync("/api/status", Z906JsonContext.Default.Z906Status, ct)
           ?? throw new InvalidOperationException("Leere Status-Antwort");

    public async Task<int> GetTemperatureAsync(CancellationToken ct = default)
    {
        var temp = await _http.GetFromJsonAsync("/api/temp", Z906JsonContext.Default.TempResponse, ct);
        return temp?.Temperature ?? 0;
    }

    public async Task<VersionResponse> GetVersionAsync(CancellationToken ct = default)
        => await _http.GetFromJsonAsync("/api/version", Z906JsonContext.Default.VersionResponse, ct)
           ?? throw new InvalidOperationException("Leere Versions-Antwort");

    public async Task<string?> GetServerUrlAsync(CancellationToken ct = default)
    {
        var config = await _http.GetFromJsonAsync("/api/settings", Z906JsonContext.Default.ServerUrlResponse, ct);
        return config?.ServerUrl;
    }

    public async Task SaveServerUrlAsync(string serverUrl, CancellationToken ct = default)
    {
        var body = new ServerUrlRequest { ServerUrl = Normalize(serverUrl) };
        var json = JsonSerializer.Serialize(body, Z906JsonContext.Default.ServerUrlRequest);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync("/api/settings", content, ct);
        response.EnsureSuccessStatusCode();
    }

    public Task<Z906Status> SetPowerAsync(bool on, CancellationToken ct = default)
        => PostAsync("/api/power", new PowerRequest { On = on }, Z906JsonContext.Default.PowerRequest, ct);

    public Task<Z906Status> SetMuteAsync(bool on, CancellationToken ct = default)
        => PostAsync("/api/mute", new MuteRequest { On = on }, Z906JsonContext.Default.MuteRequest, ct);

    public Task<Z906Status> SetInputAsync(string input, CancellationToken ct = default)
        => PostAsync("/api/input", new InputRequest { Input = input }, Z906JsonContext.Default.InputRequest, ct);

    public Task<Z906Status> SetEffectAsync(string effect, CancellationToken ct = default)
        => PostAsync("/api/effect", new EffectRequest { Effect = effect }, Z906JsonContext.Default.EffectRequest, ct);

    public Task<Z906Status> SetVolumeAsync(string channel, int level, CancellationToken ct = default)
        => PostAsync("/api/volume", new VolumeRequest { Channel = channel, Level = level }, Z906JsonContext.Default.VolumeRequest, ct);

    private async Task<Z906Status> PostAsync<T>(string path, T body, JsonTypeInfo<T> typeInfo, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(body, typeInfo);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync(path, content, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(Z906JsonContext.Default.Z906Status, ct)
               ?? throw new InvalidOperationException("Leere Antwort");
    }

    public void Dispose() => _http.Dispose();
}
