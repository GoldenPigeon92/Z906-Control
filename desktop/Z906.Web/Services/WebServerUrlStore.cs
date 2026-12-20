using System;
using System.Threading;
using System.Threading.Tasks;
using Z906.Shared.Services;

namespace Z906.Web.Services;

internal sealed class WebServerUrlStore : IServerUrlStore
{
    private readonly string _hostUrl;

    public WebServerUrlStore(string browserUrl)
    {
        _hostUrl = HostFrom(browserUrl);
    }

    public async Task<string?> LoadAsync(CancellationToken ct = default)
    {
        using var api = new Z906ApiClient(_hostUrl);
        try
        {
            var saved = await api.GetServerUrlAsync(ct);
            return string.IsNullOrWhiteSpace(saved) ? api.BaseUrl : saved;
        }
        catch
        {
            return api.BaseUrl;
        }
    }

    public async Task SaveAsync(string serverUrl, CancellationToken ct = default)
    {
        using var api = new Z906ApiClient(_hostUrl);
        try
        {
            await api.SaveServerUrlAsync(serverUrl, ct);
        }
        catch
        {
        }
    }

    private static string HostFrom(string browserUrl)
    {
        if (Uri.TryCreate(browserUrl, UriKind.Absolute, out var uri))
            return uri.GetLeftPart(UriPartial.Authority);

        return Z906ApiClient.Normalize(browserUrl);
    }
}
