using System.Threading;
using System.Threading.Tasks;

namespace Z906.Shared.Services;

public interface IServerUrlStore
{
    Task<string?> LoadAsync(CancellationToken ct = default);

    Task SaveAsync(string serverUrl, CancellationToken ct = default);
}
