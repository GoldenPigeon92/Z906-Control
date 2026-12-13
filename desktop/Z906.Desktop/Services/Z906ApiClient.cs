using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Z906.Desktop.Models;

namespace Z906.Desktop.Services;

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
        => await _http.GetFromJsonAsync<Z906Status>("/api/status", Z906Json.Options, ct)
           ?? throw new InvalidOperationException("Leere Status-Antwort");

    public async Task<int> GetTemperatureAsync(CancellationToken ct = default)
    {
        var temp = await _http.GetFromJsonAsync<TempResponse>("/api/temp", Z906Json.Options, ct);
        return temp?.Temperature ?? 0;
    }

    public Task<Z906Status> SetPowerAsync(bool on, CancellationToken ct = default)
        => PostAsync("/api/power", new { on }, ct);

    public Task<Z906Status> SetMuteAsync(bool on, CancellationToken ct = default)
        => PostAsync("/api/mute", new { on }, ct);

    public Task<Z906Status> SetInputAsync(string input, CancellationToken ct = default)
        => PostAsync("/api/input", new { input }, ct);

    public Task<Z906Status> SetEffectAsync(string effect, CancellationToken ct = default)
        => PostAsync("/api/effect", new { effect }, ct);

    public Task<Z906Status> SetVolumeAsync(string channel, int level, CancellationToken ct = default)
        => PostAsync("/api/volume", new { channel, level }, ct);

    private async Task<Z906Status> PostAsync<T>(string path, T body, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(body, Z906Json.Options);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync(path, content, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Z906Status>(Z906Json.Options, ct)
               ?? throw new InvalidOperationException("Leere Antwort");
    }

    public void Dispose() => _http.Dispose();
}
