using System.Text.Json;
using Tali.Mobile.Models;

namespace Tali.Mobile.Services;

public sealed partial class TaliSupabaseSyncService
{
    private static TaliCloudSyncResult PausedResult() => new()
    {
        Success = false, Message = "Sincronización en pausa: revisa los datos locales y la nube antes de activarla."
    };

    public async Task<TaliCloudReviewResult> ReviewCloudAsync(TaliStore store, CancellationToken cancellationToken = default)
    {
        if (!store.CloudSyncPaused || !store.LocalDataReviewed)
            return new(false, 0, 0, "Primero revisa los datos locales con la sincronización en pausa.");
        if (!store.CloudSyncConfigured || !Guid.TryParse(store.Data.Config.NegocioSyncId, out _)
            || !Uri.TryCreate(store.Data.Config.SupabaseUrl, UriKind.Absolute, out var uri) || uri.Scheme != "https"
            || TaliConfig.IsBlockedSupabaseSecret(store.Data.Config.SupabaseAnonKey))
            return new(false, 0, 0, "No se pudo validar la configuración del negocio. La sincronización continúa en pausa.");
        var remoteCount = 0;
        var conflicts = 0;
        decimal income = 0, expenses = 0, receivable = 0;
        var payments = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var liabilities = new List<(string Id, decimal Total)>();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        var reviewToken = deadline.Token;
        try
        {
            var token = await authSession.GetValidAccessTokenAsync(store.Data.Config, reviewToken);
            async Task<List<JsonElement>> Read(string path)
            {
                using var request = CreateRequest(store, token, HttpMethod.Get, BuildRestEndpoint(store, path), pausedReadOnly: true);
                using var response = await httpClient.SendAsync(request, reviewToken);
                await EnsureSuccessAsync(response, "revisar la nube sin enviar cambios");
                using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(reviewToken), cancellationToken: reviewToken);
                if (json.RootElement.ValueKind != JsonValueKind.Array) throw new InvalidDataException();
                return json.RootElement.EnumerateArray().Select(x => x.Clone()).ToList();
            }
            var businessId = Uri.EscapeDataString(store.Data.Config.NegocioSyncId);
            var business = await Read($"negocios?id=eq.{businessId}&select=id,nombre,duena,moneda");
            if (business.Count != 1 || !SameId(business[0].GetProperty("id").GetString(), store.Data.Config.NegocioSyncId))
                return new(false, 0, 1, "No se pudo confirmar el acceso al negocio en la nube. Continúa en pausa.");
            if (business[0].GetProperty("nombre").GetString() != store.Data.Config.Negocio
                || business[0].GetProperty("duena").GetString() != store.Data.Config.Duena
                || business[0].GetProperty("moneda").GetString() != store.Data.Config.Moneda)
                return new(false, 0, 1, "Nombre, saludo o moneda difieren de la nube. Revisa la configuración antes de activar.");

            var groups = new (string Table, IEnumerable<SyncTrackedModel> Rows, bool LocalId)[]
            {
                ("productos", store.Data.Productos, true), ("clientes", store.Data.Clientes, true),
                ("presupuestos", store.Data.Presupuestos, true), ("presupuesto_items", store.Data.Presupuestos.SelectMany(x => x.Items), false),
                ("pedidos", store.Data.Pedidos, true), ("pedido_items", store.Data.Pedidos.SelectMany(x => x.Items), false),
                ("movimientos_financieros", store.Data.Movimientos, true), ("solicitudes_pedido", store.Data.Solicitudes, true),
                ("solicitud_pedido_items", store.Data.Solicitudes.SelectMany(x => x.Items), false), ("usuarios", store.Data.Usuarios, true),
                ("proveedores", store.Data.Proveedores, true), ("cuentas_por_pagar", store.Data.CuentasPorPagar, true)
            };
            foreach (var group in groups)
            {
                var locals = group.Rows.ToDictionary(x => x.SyncId, StringComparer.OrdinalIgnoreCase);
                var localIds = group.LocalId ? group.Rows.ToDictionary(LocalId) : new Dictionary<int, SyncTrackedModel>();
                for (var offset = 0; ; offset += 1000)
                {
                    var columns = group.LocalId ? "id,local_id,updated_at,deleted_at" : "id,updated_at,deleted_at";
                    columns += group.Table switch
                    {
                        "movimientos_financieros" => ",tipo,estado,monto,cuenta_por_pagar_id",
                        "pedidos" => ",estado,saldo_pendiente",
                        "cuentas_por_pagar" => ",estado,total",
                        _ => ""
                    };
                    var rows = await Read($"{group.Table}?negocio_id=eq.{businessId}&select={columns}&order=id.asc&limit=1000&offset={offset}");
                    foreach (var row in rows)
                    {
                        var id = row.GetProperty("id").GetString();
                        if (!Guid.TryParse(id, out _)) throw new InvalidDataException();
                        var updated = row.GetProperty("updated_at").GetDateTimeOffset().UtcDateTime;
                        var deleted = row.GetProperty("deleted_at").ValueKind != JsonValueKind.Null;
                        if (!deleted && group.Table == "movimientos_financieros" && row.GetProperty("estado").GetString() != "Cancelado")
                        {
                            var amount = row.GetProperty("monto").GetDecimal();
                            if (row.GetProperty("tipo").GetString() == "Ingreso") income += amount;
                            else if (row.GetProperty("tipo").GetString() == "Egreso")
                            {
                                expenses += amount;
                                if (row.GetProperty("cuenta_por_pagar_id").ValueKind == JsonValueKind.String)
                                {
                                    var accountId = row.GetProperty("cuenta_por_pagar_id").GetString()!;
                                    payments[accountId] = payments.GetValueOrDefault(accountId) + amount;
                                }
                            }
                        }
                        if (!deleted && group.Table == "pedidos" && row.GetProperty("estado").GetString() != "Cancelado")
                            receivable += row.GetProperty("saldo_pendiente").GetDecimal();
                        if (!deleted && group.Table == "cuentas_por_pagar" && row.GetProperty("estado").GetString() != "Cancelada")
                            liabilities.Add((id!, row.GetProperty("total").GetDecimal()));
                        remoteCount++;
                        if (locals.TryGetValue(id!, out var local))
                        {
                            var pending = !local.LastSyncedAtUtc.HasValue || local.UpdatedAtUtc > local.LastSyncedAtUtc.Value;
                            if (pending && updated.Ticks > (local.LastSyncedAtUtc?.Ticks ?? 0) && updated.Ticks != local.UpdatedAtUtc.Ticks)
                                conflicts++;
                        }
                        else if (group.LocalId && row.GetProperty("local_id").ValueKind == JsonValueKind.Number
                            && row.GetProperty("local_id").TryGetInt32(out var localId)
                            && localIds.ContainsKey(localId)) conflicts++;
                    }
                    if (rows.Count < 1000) break;
                }
            }
            var pendingCount = groups.Sum(g => g.Rows.Count(x => !x.LastSyncedAtUtc.HasValue || x.UpdatedAtUtc > x.LastSyncedAtUtc.Value));
            if (!store.CloudSyncPaused || !store.LocalDataReviewed)
                return new(false, remoteCount, conflicts, "Los datos locales cambiaron durante la revisión. Revisa de nuevo antes de activar.");
            var payable = liabilities.Sum(x => Math.Max(0, x.Total - payments.GetValueOrDefault(x.Id)));
            return new(conflicts == 0, remoteCount, conflicts, conflicts == 0
                ? $"Revisión sin enviar cambios: {remoteCount} registro(s) en la nube y {pendingCount} cambio(s) local(es) pendiente(s).\n"
                    + $"Nube ({store.Data.Config.Moneda}): ingresos {income:N2}, egresos {expenses:N2}, por cobrar {receivable:N2}, por pagar {payable:N2}.\n"
                    + "Compara con los datos locales. Al activar se recibirán y enviarán cambios."
                : $"Se encontraron {conflicts} conflicto(s) de cambios o identidad. La sincronización continúa en pausa; requiere conciliación.",
                income, expenses, receivable, payable);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch { return new(false, remoteCount, conflicts, "No se completó la revisión de acceso, conexión o esquema de la nube. No se enviaron cambios; continúa en pausa."); }
    }

    private static int LocalId(SyncTrackedModel row) => row switch
    {
        Producto x => x.Id, Cliente x => x.Id, Presupuesto x => x.Id, Pedido x => x.Id,
        MovimientoFinanciero x => x.Id, SolicitudPedido x => x.Id, Usuario x => x.Id,
        Proveedor x => x.Id, CuentaPorPagar x => x.Id, _ => throw new InvalidDataException()
    };
}
