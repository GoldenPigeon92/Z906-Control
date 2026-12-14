using System;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Z906.Shared.Models;

namespace Z906.Shared.Services;

/// <summary>
/// Hält eine WebSocket-Verbindung zu <c>/ws/status</c> offen, meldet Status-
/// Updates und verbindet sich bei Abbruch automatisch neu.
/// </summary>
public sealed class StatusWebSocketClient
{
    private readonly Z906ApiClient _api;
    private readonly byte[] _buffer = new byte[16 * 1024];

    public event Action<Z906Status>? StatusReceived;
    public event Action<bool>? ConnectionChanged;

    public StatusWebSocketClient(Z906ApiClient api) => _api = api;

    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            using var socket = new ClientWebSocket();
            if (!OperatingSystem.IsBrowser())
                socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(2);
            var connected = false;
            try
            {
                using (var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    connectCts.CancelAfter(TimeSpan.FromSeconds(6));
                    await socket.ConnectAsync(_api.StatusSocketUri, connectCts.Token);
                }

                connected = true;
                ConnectionChanged?.Invoke(true);

                var builder = new StringBuilder();
                while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    WebSocketReceiveResult result;
                    using (var receiveCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        receiveCts.CancelAfter(TimeSpan.FromSeconds(5));
                        result = await socket.ReceiveAsync(_buffer, receiveCts.Token);
                    }

                    if (result.MessageType == WebSocketMessageType.Close)
                        break;

                    builder.Append(Encoding.UTF8.GetString(_buffer, 0, result.Count));
                    if (!result.EndOfMessage)
                        continue;

                    var payload = builder.ToString();
                    builder.Clear();
                    if (string.IsNullOrWhiteSpace(payload))
                        continue;

                    var envelope = JsonSerializer.Deserialize(payload, Z906JsonContext.Default.StatusEnvelope);
                    if (envelope?.Type == "status" && envelope.Data is not null)
                        StatusReceived?.Invoke(envelope.Data);
                }
            }
            catch (OperationCanceledException)
            {
                if (ct.IsCancellationRequested)
                    break;

                // Connect-/receive-timeout: treat as lost and reconnect below.
            }
            catch
            {
                // Verbindung verloren – unten neu versuchen.
            }
            finally
            {
                if (connected)
                    ConnectionChanged?.Invoke(false);
            }

            if (ct.IsCancellationRequested)
                break;

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
