using System.Net.WebSockets;
using System.Text.Json;
using Tali.Mobile.Models;

namespace Tali.Mobile.Services;

// Notifications invalidate the cache. REST remains the authority for data and RLS.
public sealed class TaliRealtimeListener(ISupabaseAuthSessionService auth)
{
    public string Status { get; private set; } = "connecting";
    internal static readonly string[] Tables = ["negocios", "usuarios", "productos", "clientes", "presupuestos", "presupuesto_items",
        "pedidos", "pedido_items", "movimientos_financieros", "solicitudes_pedido", "solicitud_pedido_items", "proveedores", "cuentas_por_pagar"];

    public async Task RunAsync(TaliConfig config, Func<Task> changed, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var token = await auth.GetValidAccessTokenAsync(config, cancellationToken);
                if (!Uri.TryCreate(config.SupabaseUrl, UriKind.Absolute, out var origin) || origin.Scheme != "https"
                    || !Guid.TryParse(config.NegocioSyncId, out _) || TaliConfig.IsBlockedSupabaseSecret(config.SupabaseAnonKey)) return;
                using var socket = new ClientWebSocket();
                using var connection = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                // Rotate the JWT and membership check even on an otherwise healthy connection.
                connection.CancelAfter(TimeSpan.FromMinutes(4));
                var endpoint = new UriBuilder(origin) { Scheme = "wss", Path = "/realtime/v1/websocket",
                    Query = "apikey=" + Uri.EscapeDataString(config.SupabaseAnonKey) + "&vsn=1.0.0" }.Uri;
                await socket.ConnectAsync(endpoint, connection.Token);
                var topic = "realtime:tali:" + config.NegocioSyncId;
                long reference = 0;
                async Task Send(string channel, string eventName, object payload)
                {
                    var bytes = JsonSerializer.SerializeToUtf8Bytes(new { topic = channel, @event = eventName, payload, @ref = Interlocked.Increment(ref reference).ToString() });
                    await socket.SendAsync(bytes.AsMemory(), WebSocketMessageType.Text, true, connection.Token);
                }
                await Send(topic, "phx_join", new { access_token = token, config = new { broadcast = new { ack = false, self = false },
                    presence = new { enabled = false }, postgres_changes = Tables.Select(table => new { @event = "*", schema = "public", table,
                        filter = (table == "negocios" ? "id" : "negocio_id") + "=eq." + config.NegocioSyncId }).ToArray() } });
                var receive = Receive();
                var heartbeat = Heartbeat();
                try { await await Task.WhenAny(receive, heartbeat); }
                finally
                {
                    connection.Cancel();
                    socket.Abort();
                    try { await Task.WhenAll(receive, heartbeat); } catch { }
                }

                async Task Heartbeat()
                {
                    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(20));
                    while (await timer.WaitForNextTickAsync(connection.Token)) await Send("phoenix", "heartbeat", new { });
                }
                async Task Receive()
                {
                    var buffer = new byte[8192];
                    while (socket.State == WebSocketState.Open)
                    {
                        using var message = new MemoryStream();
                        ValueWebSocketReceiveResult frame;
                        do
                        {
                            frame = await socket.ReceiveAsync(buffer.AsMemory(), connection.Token);
                            if (frame.MessageType == WebSocketMessageType.Close) return;
                            message.Write(buffer, 0, frame.Count);
                            if (message.Length > 1024 * 1024) throw new InvalidDataException("Realtime frame too large");
                        } while (!frame.EndOfMessage);
                        using var json = JsonDocument.Parse(message.ToArray());
                        if (!json.RootElement.TryGetProperty("event", out var eventName)) continue;
                        if (eventName.GetString() == "postgres_changes") await changed();
                        if (eventName.GetString() == "system")
                        {
                            var payload = json.RootElement.GetProperty("payload");
                            Status = payload.ToString();
                            if (payload.TryGetProperty("status", out var status) && status.GetString() == "ok") await changed();
                        }
                        if (eventName.GetString() is "phx_error" or "phx_close") return;
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
            catch { /* Offline, expired token or publication unavailable: REST timer still reconciles. */ }
            try { await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}
