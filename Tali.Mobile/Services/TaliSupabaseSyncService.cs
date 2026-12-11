using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tali.Mobile.Models;

namespace Tali.Mobile.Services;

public interface ITaliCloudSyncService
{
    Task<TaliCloudReviewResult> ReviewCloudAsync(TaliStore store, CancellationToken cancellationToken = default)
        => Task.FromException<TaliCloudReviewResult>(new NotSupportedException("La revisión de nube no está disponible en este entorno."));
    Task<TaliCloudSyncResult> SyncAsync(TaliStore store, CancellationToken cancellationToken = default);
    Task<TaliCloudSyncResult> SyncSolicitudesAsync(TaliStore store, CancellationToken cancellationToken = default);
    Task<TaliCloudSyncResult> UploadPackagedBackupMovementsAsync(TaliStore store, CancellationToken cancellationToken = default);
}

public sealed partial class TaliSupabaseSyncService(HttpClient httpClient, ISupabaseAuthSessionService authSession) : ITaliCloudSyncService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public Task<TaliCloudSyncResult> SyncSolicitudesAsync(TaliStore store, CancellationToken cancellationToken = default)
        => SyncAsync(store, cancellationToken);

    public async Task<TaliCloudSyncResult> UploadPackagedBackupMovementsAsync(TaliStore store, CancellationToken cancellationToken = default)
    {
        if (store.CloudSyncPaused) return PausedResult();
        if (!store.CloudSyncConfigured ||
            !store.Data.Config.SupabaseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParse(store.Data.Config.NegocioSyncId, out var businessId))
        {
            return new TaliCloudSyncResult { Success = false, Message = "Configura primero la URL HTTPS, la llave publishable/anon y el UUID del negocio." };
        }

        if (TaliConfig.IsBlockedSupabaseSecret(store.Data.Config.SupabaseAnonKey))
        {
            return new TaliCloudSyncResult { Success = false, Message = "Configuración insegura: service_role no puede usarse en Android." };
        }

        await using var backupStream = await FileSystem.OpenAppPackageFileAsync("backup-movements-20260923.json");
        var backup = await JsonSerializer.DeserializeAsync<TaliState>(backupStream, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }, cancellationToken);

        if (backup?.Movimientos is null || backup.Movimientos.Count != 13 ||
            !Guid.TryParse(backup.Config.NegocioSyncId, out var backupBusinessId) || businessId != backupBusinessId ||
            backup.Movimientos.Any(x => x.Id <= 0 || !Guid.TryParse(x.SyncId, out _)) ||
            backup.Movimientos.Select(x => x.Id).Distinct().Count() != 13 ||
            backup.Movimientos.Select(x => x.SyncId).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 13)
        {
            return new TaliCloudSyncResult { Success = false, Message = "El respaldo de 13 movimientos no es válido o pertenece a otro negocio." };
        }

        var accessToken = await authSession.GetValidAccessTokenAsync(store.Data.Config, cancellationToken);
        var supportsMovementState = await SupportsMovementStateAsync(store, accessToken, cancellationToken);
        var syncedAtUtc = DateTime.UtcNow;
        var businessFilter = Uri.EscapeDataString(store.Data.Config.NegocioSyncId);
        var existing = await DownloadBackupMovementIdentitiesAsync(store, accessToken, businessFilter, supportsMovementState, cancellationToken);
        var existingById = ToRowsById(existing);
        var existingByLocalId = ToRowsByLocalId(existing);
        var alreadyRegistered = MarkLocalBackupMovementsRegistered(store, backup.Movimientos, existingById, existingByLocalId, syncedAtUtc);
        var missing = backup.Movimientos.Where(x => !existingById.ContainsKey(x.SyncId) && !existingByLocalId.ContainsKey(x.Id) &&
            !store.Data.Movimientos.Any(local => (SameId(local.SyncId, x.SyncId) || local.Id == x.Id) &&
                (local.DeletedAtUtc.HasValue || local.Estado == "Cancelado" || local.UpdatedAtUtc > x.UpdatedAtUtc))).ToList();

        if (missing.Count == 0)
        {
            if (alreadyRegistered > 0)
                await store.SaveAsync();

            return new TaliCloudSyncResult
            {
                Success = true,
                Message = $"Respaldo revisado: 0 movimientos enviados; los registros ya existen o se omitieron para conservar cambios locales y {alreadyRegistered} quedaron visibles/sincronizados en este celular."
            };
        }

        var requiredOrderIds = missing.Where(x => x.PedidoId.HasValue).Select(x => x.PedidoId!.Value).Distinct().ToList();
        List<BackupIdentityRow> cloudOrders = requiredOrderIds.Count == 0 ? [] :
            await SendAsync<List<BackupIdentityRow>>(store, accessToken, HttpMethod.Get,
                BuildRestEndpoint(store, $"pedidos?negocio_id=eq.{businessFilter}&select=id,local_id"),
                "consultar pedidos relacionados", cancellationToken) ?? [];
        var orderIdsByLocalId = new Dictionary<int, string>();
        foreach (var localOrderId in requiredOrderIds)
        {
            var backedUpOrders = backup.Pedidos.Where(x => x.Id == localOrderId).ToList();
            if (backedUpOrders.Count != 1 || !Guid.TryParse(backedUpOrders[0].SyncId, out _))
                return new TaliCloudSyncResult { Success = false, Message = "El respaldo no contiene un pedido relacionado válido. No se envió ningún movimiento." };

            var cloudOrder = cloudOrders.FirstOrDefault(x => SameId(x.Id, backedUpOrders[0].SyncId))
                ?? cloudOrders.FirstOrDefault(x => x.LocalId == localOrderId);
            if (cloudOrder is null)
                return new TaliCloudSyncResult { Success = false, Message = "Falta en la nube un pedido relacionado con el respaldo. No se envió ningún movimiento." };

            orderIdsByLocalId[localOrderId] = cloudOrder.Id;
        }

        var rows = missing.Select(x => new MovimientoRow
        {
            Id = x.SyncId,
            NegocioId = store.Data.Config.NegocioSyncId,
            LocalId = x.Id,
            Tipo = x.Tipo,
            Estado = supportsMovementState ? x.Estado : null,
            Categoria = x.Categoria,
            Monto = x.Monto,
            Fecha = x.Fecha.Date,
            PedidoId = x.PedidoId.HasValue ? orderIdsByLocalId[x.PedidoId.Value] : null,
            PedidoLocalId = x.PedidoId,
            ExtraJson = _financeSchema ? x.ExtraJson : null, Descripcion = x.Descripcion,
            UpdatedAt = x.UpdatedAtUtc,
            DeletedAt = x.DeletedAtUtc
        }).ToList();

        using var request = CreateRequest(store, accessToken, HttpMethod.Post,
            BuildRestEndpoint(store, "movimientos_financieros?on_conflict=id"), rows,
            "resolution=ignore-duplicates,return=representation");
        using var response = await httpClient.SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, "enviar movimientos del respaldo");
        await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var insertedRows = await JsonSerializer.DeserializeAsync<List<BackupIdentityRow>>(responseStream, JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("Supabase no confirmó cuántos movimientos se insertaron.");

        var uploaded = insertedRows.Count;
        var finalRegistered = await DownloadBackupMovementIdentitiesAsync(store, accessToken, businessFilter, supportsMovementState, cancellationToken);
        var finalMarked = MarkLocalBackupMovementsRegistered(store, backup.Movimientos, ToRowsById(finalRegistered), ToRowsByLocalId(finalRegistered), syncedAtUtc);
        if (finalMarked > 0)
            await store.SaveAsync();

        return new TaliCloudSyncResult
        {
            Success = true,
            UploadedRecords = uploaded,
            Message = $"Respaldo revisado: {uploaded} movimiento(s) enviados; {13 - uploaded} ya existentes u omitidos; {finalMarked} visible(s)/sincronizado(s) en este celular. No se modificaron productos, clientes ni pedidos."
        };
    }

    public async Task<TaliCloudSyncResult> SyncAsync(TaliStore store, CancellationToken cancellationToken = default)
    {
        if (store.CloudSyncPaused) return PausedResult();
        if (!store.CloudSyncConfigured)
        {
            return new TaliCloudSyncResult
            {
                Success = false,
                Message = "Falta configurar Supabase para producción: URL HTTPS, publishable/anon key y UUID del negocio."
            };
        }

        if (TaliConfig.IsBlockedSupabaseSecret(store.Data.Config.SupabaseAnonKey))
        {
            return new TaliCloudSyncResult
            {
                Success = false,
                Message = "Configuración insegura: service_role no puede usarse en Android. Usá publishable/anon como apikey y sesión Supabase Auth como Bearer."
            };
        }

        var accessToken = await authSession.GetValidAccessTokenAsync(store.Data.Config, cancellationToken);
        var progress = new SyncProgress();
        var syncedAtUtc = DateTime.UtcNow;
        var stage = "preparar sincronización";

        try
        {
            stage = "validar actualización financiera";
            stage = "validar actualización de movimientos";
            var supportsMovementState = await SupportsMovementStateAsync(store, accessToken, cancellationToken);
            var supportsPayables = supportsMovementState && await SupportsPayablesAsync(store, accessToken, cancellationToken);
            _financeSchema = supportsPayables && await SupportsFinanceSchemaAsync(store, accessToken, cancellationToken);
            if (!_financeSchema && (store.Data.Movimientos.Any(x => x.ExtraJson.Length > 0) || store.Data.Proveedores.Any(x => x.ExtraJson.Length > 0) || store.Data.CuentasPorPagar.Any(x => x.ExtraJson.Length > 0))) throw new InvalidOperationException("Falta finance-upgrade.sql en el servidor; los nuevos datos se conservan localmente.");
            string? payableWarning = null;
            stage = "negocio/configuración";
            await DownloadNegocioAsync(store, accessToken, progress, syncedAtUtc, cancellationToken);
            await UploadNegocioAsync(store, accessToken, progress, syncedAtUtc, cancellationToken);

            stage = "usuarios y roles";
            await DownloadUsuariosAsync(store, accessToken, progress, syncedAtUtc, cancellationToken);
            await UploadRowsAsync(store, accessToken, "usuarios", Pending(store.Data.Usuarios).Select(x => new UsuarioRow
            {
                Id = x.SyncId,
                NegocioId = store.Data.Config.NegocioSyncId,
                LocalId = x.Id,
                Nombre = x.Nombre,
                Rol = x.Rol,
                Email = EmptyToNull(x.Email),
                UpdatedAt = x.UpdatedAtUtc,
                DeletedAt = x.DeletedAtUtc
            }).ToList(), progress, syncedAtUtc, store.Data.Usuarios, cancellationToken);

            stage = "productos";
            await DownloadProductosAsync(store, accessToken, progress, syncedAtUtc, cancellationToken);
            await UploadRowsAsync(store, accessToken, "productos", Pending(store.Data.Productos).Select(x => new ProductoRow
            {
                Id = x.SyncId,
                NegocioId = store.Data.Config.NegocioSyncId,
                LocalId = x.Id,
                Nombre = x.Nombre,
                Categoria = x.Categoria,
                CostoProduccion = x.CostoProduccion,
                PrecioSugerido = x.PrecioSugerido,
                PrecioMayorista = x.PrecioMayorista <= 0 ? x.PrecioSugerido : x.PrecioMayorista,
                FotoUrl = x.FotoUrl,
                Activo = x.Activo,
                UpdatedAt = x.UpdatedAtUtc,
                DeletedAt = x.DeletedAtUtc
            }).ToList(), progress, syncedAtUtc, store.Data.Productos, cancellationToken);

            stage = "clientes";
            await DownloadClientesAsync(store, accessToken, progress, syncedAtUtc, cancellationToken);
            await UploadRowsAsync(store, accessToken, "clientes", Pending(store.Data.Clientes).Select(x => new ClienteRow
            {
                Id = x.SyncId,
                NegocioId = store.Data.Config.NegocioSyncId,
                LocalId = x.Id,
                Nombre = x.Nombre,
                Telefono = x.Telefono,
                Notas = x.Notas,
                FechaAlta = x.FechaAlta.Date,
                UpdatedAt = x.UpdatedAtUtc,
                DeletedAt = x.DeletedAtUtc
            }).ToList(), progress, syncedAtUtc, store.Data.Clientes, cancellationToken);

            stage = "presupuestos";
            await DownloadPresupuestosAsync(store, accessToken, progress, syncedAtUtc, cancellationToken);
            await UploadRowsAsync(store, accessToken, "presupuestos", Pending(store.Data.Presupuestos).Select(x => new PresupuestoRow
            {
                Id = x.SyncId,
                NegocioId = store.Data.Config.NegocioSyncId,
                LocalId = x.Id,
                ClienteId = FindSyncId(store.Data.Clientes, x.ClienteId),
                ClienteLocalId = x.ClienteId,
                Fecha = x.Fecha.Date,
                Estado = x.Estado,
                TipoVenta = x.TipoVenta,
                Total = x.Total,
                MargenEstimado = x.MargenEstimado,
                Descuento = x.Descuento,
                Notas = x.Notas,
                UpdatedAt = x.UpdatedAtUtc,
                DeletedAt = x.DeletedAtUtc
            }).ToList(), progress, syncedAtUtc, store.Data.Presupuestos, cancellationToken);

            stage = "items de presupuesto";
            await DownloadPresupuestoItemsAsync(store, accessToken, progress, syncedAtUtc, cancellationToken);
            await UploadRowsAsync(store, accessToken, "presupuesto_items", ToPresupuestoItemRows(store), progress, syncedAtUtc, store.Data.Presupuestos.SelectMany(x => x.Items), cancellationToken);

            stage = "pedidos";
            await DownloadPedidosAsync(store, accessToken, progress, syncedAtUtc, cancellationToken);
            await UploadRowsAsync(store, accessToken, "pedidos", Pending(store.Data.Pedidos).Select(x => new PedidoRow
            {
                Id = x.SyncId,
                NegocioId = store.Data.Config.NegocioSyncId,
                LocalId = x.Id,
                PresupuestoId = x.PresupuestoId.HasValue ? FindSyncId(store.Data.Presupuestos, x.PresupuestoId.Value) : null,
                PresupuestoLocalId = x.PresupuestoId,
                ClienteId = FindSyncId(store.Data.Clientes, x.ClienteId),
                ClienteLocalId = x.ClienteId,
                FechaCreacion = x.FechaCreacion.Date,
                FechaCompromiso = x.FechaCompromiso.Date,
                Estado = x.Estado,
                TipoVenta = x.TipoVenta,
                Total = x.Total,
                Anticipo = x.Anticipo,
                SaldoPendiente = x.SaldoPendiente,
                Descuento = x.Descuento,
                UpdatedAt = x.UpdatedAtUtc,
                DeletedAt = x.DeletedAtUtc
            }).ToList(), progress, syncedAtUtc, store.Data.Pedidos, cancellationToken);

            stage = "items de pedido";
            await DownloadPedidoItemsAsync(store, accessToken, progress, syncedAtUtc, cancellationToken);
            await UploadRowsAsync(store, accessToken, "pedido_items", ToPedidoItemRows(store), progress, syncedAtUtc, store.Data.Pedidos.SelectMany(x => x.Items), cancellationToken);

            stage = "solicitudes web";
            await DownloadSolicitudesAsync(store, accessToken, progress, syncedAtUtc, cancellationToken);
            await UploadRowsAsync(store, accessToken, "solicitudes_pedido", Pending(store.Data.Solicitudes).Select(x => new SolicitudRow
            {
                Id = x.SyncId,
                NegocioId = store.Data.Config.NegocioSyncId,
                LocalId = x.Id,
                PublicRequestToken = x.PublicRequestToken,
                ClienteNombre = x.ClienteNombre,
                ClienteTelefono = x.ClienteTelefono,
                ClienteEmail = x.ClienteEmail,
                ProductoSolicitado = x.ProductoSolicitado,
                Personalizacion = x.Personalizacion,
                Cantidad = Math.Max(1, x.Cantidad),
                Estado = x.Estado,
                NotasCliente = x.NotasCliente,
                NotasGestion = x.NotasGestion,
                PedidoConvertidoId = x.PedidoConvertidoId.HasValue ? FindSyncId(store.Data.Pedidos, x.PedidoConvertidoId.Value) : null,
                PedidoConvertidoLocalId = x.PedidoConvertidoId,
                FechaSolicitud = x.FechaSolicitud,
                UpdatedAt = x.UpdatedAtUtc,
                DeletedAt = x.DeletedAtUtc
            }).ToList(), progress, syncedAtUtc, store.Data.Solicitudes, cancellationToken);

            stage = "items de solicitudes web";
            await DownloadSolicitudItemsAsync(store, accessToken, progress, syncedAtUtc, cancellationToken);
            await UploadRowsAsync(store, accessToken, "solicitud_pedido_items", ToSolicitudItemRows(store), progress, syncedAtUtc, store.Data.Solicitudes.SelectMany(x => x.Items), cancellationToken);

            stage = "cuentas por pagar";
            if (supportsPayables) payableWarning = await SyncPayablesAsync(store, accessToken, progress, syncedAtUtc, cancellationToken);
            else if (HasPendingPayables(store)) payableWarning = "La nube necesita la migración combined-payables-update.sql. Las cuentas y sus pagos siguen pendientes en este dispositivo; la sincronización existente continúa.";

            stage = "movimientos financieros";
            await DownloadMovimientosAsync(store, accessToken, progress, syncedAtUtc, cancellationToken);
            payableWarning = await UploadMovementBatchesAsync(store, accessToken, supportsMovementState, supportsPayables,
                payableWarning, progress, syncedAtUtc, cancellationToken);

            await store.SaveAsync();

            var pendingCancellations = !supportsMovementState && store.Data.Movimientos.Any(x => x.Estado == "Cancelado" && !x.DeletedAtUtc.HasValue && NeedsUpload(x));
            return new TaliCloudSyncResult
            {
                Success = !pendingCancellations && payableWarning is null,
                DownloadedRequests = progress.DownloadedRequests,
                UploadedRequests = progress.UploadedRecords,
                DownloadedRecords = progress.DownloadedRecords,
                UploadedRecords = progress.UploadedRecords,
                SkippedLocalNewerRecords = progress.SkippedLocalNewerRecords,
                Message = (payableWarning is not null ? payableWarning + " " : "") + (pendingCancellations ? "Sincronización parcial: las cancelaciones de movimientos siguen pendientes en este celular. Aplica movement-cancellation.sql en Supabase para enviarlas. " : "") + $"Sincronización de registros compatibles: {progress.UploadedRecords} registro(s) enviados, {progress.DownloadedRecords} recibido(s), {progress.DownloadedRequests} solicitud(es) web nuevas/actualizadas. {progress.SkippedLocalNewerRecords} remoto(s) no se aplicaron porque el dato local era más nuevo; se reintentará con upsert idempotente."
            };
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            await TryPersistPartialProgressAsync(store);
            throw new InvalidOperationException($"Sincronización parcial: falló en {stage}. Enviados {progress.UploadedRecords}, recibidos {progress.DownloadedRecords}, preservados {progress.SkippedLocalNewerRecords} locales más nuevos. Reintenta; los upserts usan SyncId y no deberían duplicar lo ya aceptado. Detalle: {error.Message}", error);
        }
    }

    private async Task<bool> SupportsMovementStateAsync(TaliStore store, string accessToken, CancellationToken cancellationToken)
    {
        var endpoint = BuildRestEndpoint(store, $"movimientos_financieros?negocio_id=eq.{Uri.EscapeDataString(store.Data.Config.NegocioSyncId)}&select=estado&limit=0");
        using var request = CreateRequest(store, accessToken, HttpMethod.Get, endpoint);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (response.IsSuccessStatusCode) return true;
        var details = await response.Content.ReadAsStringAsync(cancellationToken);
        if (details.Contains("estado", StringComparison.OrdinalIgnoreCase) &&
            (details.Contains("42703", StringComparison.Ordinal) || details.Contains("PGRST204", StringComparison.Ordinal)))
            return false;
        await EnsureSuccessAsync(response, "validar el estado de movimientos");
        return false;
    }

    private async Task DownloadNegocioAsync(TaliStore store, string accessToken, SyncProgress progress, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        var endpoint = BuildRestEndpoint(store, $"negocios?id=eq.{Uri.EscapeDataString(store.Data.Config.NegocioSyncId)}&select=*");
        var rows = await SendAsync<List<NegocioRow>>(store, accessToken, HttpMethod.Get, endpoint, "recibir negocio", cancellationToken) ?? [];
        var remote = rows.FirstOrDefault();
        if (remote is null) return;

        // A fresh install must adopt the business configuration, never upload its defaults over it.
        if (store.Data.Config.LastSyncedAtUtc.HasValue && !ShouldApplyRemote(store.Data.Config, remote.UpdatedAt.UtcDateTime))
        {
            progress.SkippedLocalNewerRecords++;
            return;
        }

        store.Data.Config.NegocioSyncId = remote.Id;
        store.Data.Config.Negocio = remote.Nombre;
        store.Data.Config.Duena = remote.Duena;
        store.Data.Config.Moneda = remote.Moneda;
        store.Data.Config.UpdatedAtUtc = remote.UpdatedAt.UtcDateTime;
        store.Data.Config.DeletedAtUtc = remote.DeletedAt?.UtcDateTime;
        store.Data.Config.LastSyncedAtUtc = syncedAtUtc;
        progress.DownloadedRecords++;
    }

    private Task UploadNegocioAsync(TaliStore store, string accessToken, SyncProgress progress, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        if (!NeedsUpload(store.Data.Config)) return Task.CompletedTask;

        var rows = new List<NegocioRow>
        {
            new()
            {
                Id = store.Data.Config.NegocioSyncId,
                Nombre = store.Data.Config.Negocio,
                Duena = store.Data.Config.Duena,
                Moneda = store.Data.Config.Moneda,
                UpdatedAt = store.Data.Config.UpdatedAtUtc,
                DeletedAt = store.Data.Config.DeletedAtUtc
            }
        };

        return UploadRowsAsync(store, accessToken, "negocios", rows, progress, syncedAtUtc, new[] { store.Data.Config }, cancellationToken);
    }

    private async Task DownloadUsuariosAsync(TaliStore store, string accessToken, SyncProgress progress, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        var rows = await DownloadBusinessRowsAsync<UsuarioRow>(store, accessToken, "usuarios", "recibir usuarios", cancellationToken);
        foreach (var row in rows)
        {
            var current = FindBySyncOrLocalId(store.Data.Usuarios, row.Id, row.LocalId, x => x.Id);
            if (current is null)
            {
                store.Data.Usuarios.Add(new Usuario
                {
                    Id = LocalIdOrNext(row.LocalId, store.Data.Usuarios, x => x.Id, store),
                    SyncId = row.Id,
                    Nombre = row.Nombre,
                    Rol = row.Rol,
                    Email = row.Email ?? "",
                    UpdatedAtUtc = row.UpdatedAt.UtcDateTime,
                    DeletedAtUtc = row.DeletedAt?.UtcDateTime,
                    LastSyncedAtUtc = syncedAtUtc
                });
                progress.DownloadedRecords++;
                continue;
            }

            if (!ApplyRemoteIdentityAndCheck(current, row.Id, row.UpdatedAt.UtcDateTime, row.DeletedAt.HasValue, progress)) continue;
            current.Nombre = row.Nombre;
            current.Rol = row.Rol;
            current.Email = row.Email ?? "";
            ApplySync(current, row, syncedAtUtc);
            progress.DownloadedRecords++;
        }
    }

    private async Task DownloadProductosAsync(TaliStore store, string accessToken, SyncProgress progress, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        var rows = await DownloadBusinessRowsAsync<ProductoRow>(store, accessToken, "productos", "recibir productos", cancellationToken);
        foreach (var row in rows)
        {
            var current = FindBySyncOrLocalId(store.Data.Productos, row.Id, row.LocalId, x => x.Id);
            if (current is null)
            {
                store.Data.Productos.Add(new Producto
                {
                    Id = LocalIdOrNext(row.LocalId, store.Data.Productos, x => x.Id, store),
                    SyncId = row.Id,
                    Nombre = row.Nombre,
                    Categoria = row.Categoria,
                    CostoProduccion = row.CostoProduccion,
                    PrecioSugerido = row.PrecioSugerido,
                    PrecioMayorista = row.PrecioMayorista <= 0 ? row.PrecioSugerido : row.PrecioMayorista,
                    FotoUrl = row.FotoUrl,
                    Activo = row.Activo,
                    UpdatedAtUtc = row.UpdatedAt.UtcDateTime,
                    DeletedAtUtc = row.DeletedAt?.UtcDateTime,
                    LastSyncedAtUtc = syncedAtUtc
                });
                progress.DownloadedRecords++;
                continue;
            }

            if (!ApplyRemoteIdentityAndCheck(current, row.Id, row.UpdatedAt.UtcDateTime, row.DeletedAt.HasValue, progress)) continue;
            current.Nombre = row.Nombre;
            current.Categoria = row.Categoria;
            current.CostoProduccion = row.CostoProduccion;
            current.PrecioSugerido = row.PrecioSugerido;
            current.PrecioMayorista = row.PrecioMayorista <= 0 ? row.PrecioSugerido : row.PrecioMayorista;
            current.FotoUrl = row.FotoUrl;
            current.Activo = row.Activo;
            ApplySync(current, row, syncedAtUtc);
            progress.DownloadedRecords++;
        }
    }

    private async Task DownloadClientesAsync(TaliStore store, string accessToken, SyncProgress progress, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        var rows = await DownloadBusinessRowsAsync<ClienteRow>(store, accessToken, "clientes", "recibir clientes", cancellationToken);
        foreach (var row in rows)
        {
            var current = FindBySyncOrLocalId(store.Data.Clientes, row.Id, row.LocalId, x => x.Id);
            if (current is null)
            {
                store.Data.Clientes.Add(new Cliente
                {
                    Id = LocalIdOrNext(row.LocalId, store.Data.Clientes, x => x.Id, store),
                    SyncId = row.Id,
                    Nombre = row.Nombre,
                    Telefono = row.Telefono,
                    Notas = row.Notas,
                    FechaAlta = row.FechaAlta.Date,
                    UpdatedAtUtc = row.UpdatedAt.UtcDateTime,
                    DeletedAtUtc = row.DeletedAt?.UtcDateTime,
                    LastSyncedAtUtc = syncedAtUtc
                });
                progress.DownloadedRecords++;
                continue;
            }

            if (!ApplyRemoteIdentityAndCheck(current, row.Id, row.UpdatedAt.UtcDateTime, row.DeletedAt.HasValue, progress)) continue;
            current.Nombre = row.Nombre;
            current.Telefono = row.Telefono;
            current.Notas = row.Notas;
            current.FechaAlta = row.FechaAlta.Date;
            ApplySync(current, row, syncedAtUtc);
            progress.DownloadedRecords++;
        }
    }

    private async Task DownloadPresupuestosAsync(TaliStore store, string accessToken, SyncProgress progress, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        var rows = await DownloadBusinessRowsAsync<PresupuestoRow>(store, accessToken, "presupuestos", "recibir presupuestos", cancellationToken);
        foreach (var row in rows)
        {
            var current = FindBySyncOrLocalId(store.Data.Presupuestos, row.Id, row.LocalId, x => x.Id);
            var clienteId = ResolveLocalId(store.Data.Clientes, row.ClienteId, row.ClienteLocalId, x => x.Id);
            if (current is null)
            {
                store.Data.Presupuestos.Add(new Presupuesto
                {
                    Id = LocalIdOrNext(row.LocalId, store.Data.Presupuestos, x => x.Id, store),
                    SyncId = row.Id,
                    ClienteId = clienteId,
                    Fecha = row.Fecha.Date,
                    Estado = row.Estado,
                    TipoVenta = row.TipoVenta,
                    Total = row.Total,
                    MargenEstimado = row.MargenEstimado,
                    Descuento = row.Descuento,
                    Notas = row.Notas,
                    UpdatedAtUtc = row.UpdatedAt.UtcDateTime,
                    DeletedAtUtc = row.DeletedAt?.UtcDateTime,
                    LastSyncedAtUtc = syncedAtUtc
                });
                progress.DownloadedRecords++;
                continue;
            }

            if (!ApplyRemoteIdentityAndCheck(current, row.Id, row.UpdatedAt.UtcDateTime, row.DeletedAt.HasValue, progress)) continue;
            if (current.Estado == "Cancelado" && row.Estado != "Cancelado")
            {
                progress.SkippedLocalNewerRecords++;
                continue;
            }
            current.ClienteId = clienteId;
            current.Fecha = row.Fecha.Date;
            current.Estado = row.Estado;
            current.TipoVenta = row.TipoVenta;
            current.Total = row.Total;
            current.MargenEstimado = row.MargenEstimado;
            current.Descuento = row.Descuento;
            current.Notas = row.Notas;
            ApplySync(current, row, syncedAtUtc);
            progress.DownloadedRecords++;
        }
    }

    private async Task DownloadPresupuestoItemsAsync(TaliStore store, string accessToken, SyncProgress progress, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        var rows = await DownloadBusinessRowsAsync<PresupuestoItemRow>(store, accessToken, "presupuesto_items", "recibir items de presupuesto", cancellationToken);
        foreach (var row in rows)
        {
            var quote = store.Data.Presupuestos.FirstOrDefault(x => SameId(x.SyncId, row.PresupuestoId));
            if (quote is null) continue;
            var current = quote.Items.FirstOrDefault(x => SameId(x.SyncId, row.Id));
            if (current is null)
            {
                quote.Items.Add(new PresupuestoItem
                {
                    SyncId = row.Id,
                    ProductoId = ResolveLocalId(store.Data.Productos, row.ProductoId, row.ProductoLocalId, x => x.Id),
                    Cantidad = Math.Max(1, row.Cantidad),
                    Personalizacion = row.Personalizacion,
                    PrecioUnitario = row.PrecioUnitario,
                    UpdatedAtUtc = row.UpdatedAt.UtcDateTime,
                    DeletedAtUtc = row.DeletedAt?.UtcDateTime,
                    LastSyncedAtUtc = syncedAtUtc
                });
                progress.DownloadedRecords++;
                continue;
            }

            if (!ApplyRemoteIdentityAndCheck(current, row.Id, row.UpdatedAt.UtcDateTime, row.DeletedAt.HasValue, progress)) continue;
            current.ProductoId = ResolveLocalId(store.Data.Productos, row.ProductoId, row.ProductoLocalId, x => x.Id);
            current.Cantidad = Math.Max(1, row.Cantidad);
            current.Personalizacion = row.Personalizacion;
            current.PrecioUnitario = row.PrecioUnitario;
            ApplySync(current, row, syncedAtUtc);
            progress.DownloadedRecords++;
        }
    }

    private async Task DownloadPedidosAsync(TaliStore store, string accessToken, SyncProgress progress, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        var rows = await DownloadBusinessRowsAsync<PedidoRow>(store, accessToken, "pedidos", "recibir pedidos", cancellationToken);
        foreach (var row in rows)
        {
            var current = FindBySyncOrLocalId(store.Data.Pedidos, row.Id, row.LocalId, x => x.Id);
            var clienteId = ResolveLocalId(store.Data.Clientes, row.ClienteId, row.ClienteLocalId, x => x.Id);
            if (current is null)
            {
                store.Data.Pedidos.Add(new Pedido
                {
                    Id = LocalIdOrNext(row.LocalId, store.Data.Pedidos, x => x.Id, store),
                    SyncId = row.Id,
                    PresupuestoId = ResolveOptionalLocalId(store.Data.Presupuestos, row.PresupuestoId, row.PresupuestoLocalId, x => x.Id),
                    ClienteId = clienteId,
                    FechaCreacion = row.FechaCreacion.Date,
                    FechaCompromiso = row.FechaCompromiso.Date,
                    Estado = row.Estado,
                    TipoVenta = row.TipoVenta,
                    Total = row.Total,
                    Anticipo = row.Anticipo,
                    SaldoPendiente = row.SaldoPendiente,
                    Descuento = row.Descuento,
                    UpdatedAtUtc = row.UpdatedAt.UtcDateTime,
                    DeletedAtUtc = row.DeletedAt?.UtcDateTime,
                    LastSyncedAtUtc = syncedAtUtc
                });
                progress.DownloadedRecords++;
                continue;
            }

            if (!ApplyRemoteIdentityAndCheck(current, row.Id, row.UpdatedAt.UtcDateTime, row.DeletedAt.HasValue, progress)) continue;
            if (current.Estado == "Cancelado" && row.Estado != "Cancelado")
            {
                progress.SkippedLocalNewerRecords++;
                continue;
            }
            current.PresupuestoId = ResolveOptionalLocalId(store.Data.Presupuestos, row.PresupuestoId, row.PresupuestoLocalId, x => x.Id);
            current.ClienteId = clienteId;
            current.FechaCreacion = row.FechaCreacion.Date;
            current.FechaCompromiso = row.FechaCompromiso.Date;
            current.Estado = row.Estado;
            current.TipoVenta = row.TipoVenta;
            current.Total = row.Total;
            current.Anticipo = row.Anticipo;
            current.SaldoPendiente = row.SaldoPendiente;
            current.Descuento = row.Descuento;
            ApplySync(current, row, syncedAtUtc);
            progress.DownloadedRecords++;
        }
    }

    private async Task DownloadPedidoItemsAsync(TaliStore store, string accessToken, SyncProgress progress, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        var rows = await DownloadBusinessRowsAsync<PedidoItemRow>(store, accessToken, "pedido_items", "recibir items de pedido", cancellationToken);
        foreach (var row in rows)
        {
            var order = store.Data.Pedidos.FirstOrDefault(x => SameId(x.SyncId, row.PedidoId));
            if (order is null) continue;
            var current = order.Items.FirstOrDefault(x => SameId(x.SyncId, row.Id));
            if (current is null)
            {
                order.Items.Add(new PedidoItem
                {
                    SyncId = row.Id,
                    ProductoId = ResolveLocalId(store.Data.Productos, row.ProductoId, row.ProductoLocalId, x => x.Id),
                    Cantidad = Math.Max(1, row.Cantidad),
                    Personalizacion = row.Personalizacion,
                    PrecioUnitario = row.PrecioUnitario,
                    CostoUnitario = row.CostoUnitario,
                    UpdatedAtUtc = row.UpdatedAt.UtcDateTime,
                    DeletedAtUtc = row.DeletedAt?.UtcDateTime,
                    LastSyncedAtUtc = syncedAtUtc
                });
                progress.DownloadedRecords++;
                continue;
            }

            if (!ApplyRemoteIdentityAndCheck(current, row.Id, row.UpdatedAt.UtcDateTime, row.DeletedAt.HasValue, progress)) continue;
            current.ProductoId = ResolveLocalId(store.Data.Productos, row.ProductoId, row.ProductoLocalId, x => x.Id);
            current.Cantidad = Math.Max(1, row.Cantidad);
            current.Personalizacion = row.Personalizacion;
            current.PrecioUnitario = row.PrecioUnitario;
            current.CostoUnitario = row.CostoUnitario;
            ApplySync(current, row, syncedAtUtc);
            progress.DownloadedRecords++;
        }
    }

    private async Task DownloadSolicitudesAsync(TaliStore store, string accessToken, SyncProgress progress, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        var rows = await DownloadBusinessRowsAsync<SolicitudRow>(store, accessToken, "solicitudes_pedido", "recibir solicitudes web", cancellationToken);
        foreach (var row in rows)
        {
            var current = FindBySyncOrLocalId(store.Data.Solicitudes, row.Id, row.LocalId, x => x.Id)
                ?? store.Data.Solicitudes.FirstOrDefault(x => SameId(x.PublicRequestToken, row.PublicRequestToken));
            if (current is null)
            {
                store.Data.Solicitudes.Add(new SolicitudPedido
                {
                    Id = LocalIdOrNext(row.LocalId, store.Data.Solicitudes, x => x.Id, store),
                    SyncId = row.Id,
                    PublicRequestToken = row.PublicRequestToken,
                    ClienteNombre = row.ClienteNombre,
                    ClienteTelefono = row.ClienteTelefono,
                    ClienteEmail = row.ClienteEmail,
                    ProductoSolicitado = row.ProductoSolicitado,
                    Personalizacion = row.Personalizacion,
                    Cantidad = Math.Max(1, row.Cantidad),
                    Estado = row.Estado,
                    NotasCliente = row.NotasCliente,
                    NotasGestion = row.NotasGestion,
                    PedidoConvertidoId = ResolveOptionalLocalId(store.Data.Pedidos, row.PedidoConvertidoId, row.PedidoConvertidoLocalId, x => x.Id),
                    FechaSolicitud = row.FechaSolicitud.DateTime,
                    UpdatedAtUtc = row.UpdatedAt.UtcDateTime,
                    DeletedAtUtc = row.DeletedAt?.UtcDateTime,
                    LastSyncedAtUtc = syncedAtUtc
                });
                progress.DownloadedRecords++;
                progress.DownloadedRequests++;
                continue;
            }

            if (!ApplyRemoteIdentityAndCheck(current, row.Id, row.UpdatedAt.UtcDateTime, row.DeletedAt.HasValue, progress)) continue;
            current.PublicRequestToken = row.PublicRequestToken;
            current.ClienteNombre = row.ClienteNombre;
            current.ClienteTelefono = row.ClienteTelefono;
            current.ClienteEmail = row.ClienteEmail;
            current.ProductoSolicitado = row.ProductoSolicitado;
            current.Personalizacion = row.Personalizacion;
            current.Cantidad = Math.Max(1, row.Cantidad);
            current.Estado = row.Estado;
            current.NotasCliente = row.NotasCliente;
            current.NotasGestion = row.NotasGestion;
            current.PedidoConvertidoId = ResolveOptionalLocalId(store.Data.Pedidos, row.PedidoConvertidoId, row.PedidoConvertidoLocalId, x => x.Id);
            current.FechaSolicitud = row.FechaSolicitud.DateTime;
            ApplySync(current, row, syncedAtUtc);
            progress.DownloadedRecords++;
            progress.DownloadedRequests++;
        }
    }

    private async Task DownloadSolicitudItemsAsync(TaliStore store, string accessToken, SyncProgress progress, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        var rows = await DownloadBusinessRowsAsync<SolicitudItemRow>(store, accessToken, "solicitud_pedido_items", "recibir items de solicitudes web", cancellationToken);
        foreach (var row in rows)
        {
            var request = store.Data.Solicitudes.FirstOrDefault(x => SameId(x.SyncId, row.SolicitudPedidoId));
            if (request is null) continue;
            var current = request.Items.FirstOrDefault(x => SameId(x.SyncId, row.Id));
            if (current is null)
            {
                request.Items.Add(new SolicitudPedidoItem
                {
                    SyncId = row.Id,
                    ProductoId = ResolveLocalId(store.Data.Productos, row.ProductoId, row.ProductoLocalId, x => x.Id),
                    Cantidad = Math.Max(1, row.Cantidad),
                    Personalizacion = row.Personalizacion,
                    PrecioUnitario = row.PrecioUnitario,
                    UpdatedAtUtc = row.UpdatedAt.UtcDateTime,
                    DeletedAtUtc = row.DeletedAt?.UtcDateTime,
                    LastSyncedAtUtc = syncedAtUtc
                });
                progress.DownloadedRecords++;
                continue;
            }

            if (!ApplyRemoteIdentityAndCheck(current, row.Id, row.UpdatedAt.UtcDateTime, row.DeletedAt.HasValue, progress)) continue;
            current.ProductoId = ResolveLocalId(store.Data.Productos, row.ProductoId, row.ProductoLocalId, x => x.Id);
            current.Cantidad = Math.Max(1, row.Cantidad);
            current.Personalizacion = row.Personalizacion;
            current.PrecioUnitario = row.PrecioUnitario;
            ApplySync(current, row, syncedAtUtc);
            progress.DownloadedRecords++;
        }
    }

    private async Task DownloadMovimientosAsync(TaliStore store, string accessToken, SyncProgress progress, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        var rows = await DownloadBusinessRowsAsync<MovimientoRow>(store, accessToken, "movimientos_financieros", "recibir ingresos/egresos", cancellationToken);
        foreach (var row in rows)
        {
            if (!string.IsNullOrWhiteSpace(row.CuentaPorPagarId) && !store.Data.CuentasPorPagar.Any(x => SameId(x.SyncId, row.CuentaPorPagarId)))
            {
                progress.SkippedLocalNewerRecords++;
                continue;
            }
            var current = FindBySyncOrLocalId(store.Data.Movimientos, row.Id, row.CuentaPorPagarId is null ? row.LocalId : null, x => x.Id);
            if (current is null)
            {
                store.Data.Movimientos.Add(new MovimientoFinanciero
                {
                    Id = LocalIdOrNext(row.LocalId, store.Data.Movimientos, x => x.Id, store),
                    SyncId = row.Id,
                    Tipo = row.Tipo,
                    Estado = row.Estado ?? "Activo",
                    Categoria = row.Categoria,
                    Monto = row.Monto,
                    Fecha = row.Fecha.Date,
                    PedidoId = ResolveOptionalLocalId(store.Data.Pedidos, row.PedidoId, row.PedidoLocalId, x => x.Id),
                    ExtraJson = row.ExtraJson ?? "", Descripcion = row.Descripcion,
                    CuentaPorPagarId = ResolvePayableLocalId(store, row.CuentaPorPagarId),
                    UpdatedAtUtc = row.UpdatedAt.UtcDateTime,
                    DeletedAtUtc = row.DeletedAt?.UtcDateTime,
                    LastSyncedAtUtc = syncedAtUtc
                });
                progress.DownloadedRecords++;
                continue;
            }

            if (current.CuentaPorPagarId.HasValue && NeedsUpload(current))
            {
                progress.SkippedLocalNewerRecords++;
                continue;
            }
            if (!ApplyRemoteIdentityAndCheck(current, row.Id, row.UpdatedAt.UtcDateTime, row.DeletedAt.HasValue, progress)) continue;
            if (current.Estado == "Cancelado" && row.Estado != "Cancelado")
            {
                progress.SkippedLocalNewerRecords++;
                continue;
            }
            current.Tipo = row.Tipo;
            current.Estado = row.Estado ?? "Activo";
            current.Categoria = row.Categoria;
            current.Monto = row.Monto;
            current.Fecha = row.Fecha.Date;
            current.PedidoId = ResolveOptionalLocalId(store.Data.Pedidos, row.PedidoId, row.PedidoLocalId, x => x.Id);
            current.ExtraJson = row.ExtraJson ?? current.ExtraJson; current.Descripcion = row.Descripcion;
            current.CuentaPorPagarId = ResolvePayableLocalId(store, row.CuentaPorPagarId) ?? current.CuentaPorPagarId;
            ApplySync(current, row, syncedAtUtc);
            progress.DownloadedRecords++;
        }
    }

    private static IReadOnlyList<PresupuestoItemRow> ToPresupuestoItemRows(TaliStore store)
        => store.Data.Presupuestos.SelectMany(quote => quote.Items.Where(NeedsUpload).Select(item => new PresupuestoItemRow
        {
            Id = item.SyncId,
            NegocioId = store.Data.Config.NegocioSyncId,
            PresupuestoId = quote.SyncId,
            ProductoId = FindSyncId(store.Data.Productos, item.ProductoId),
            ProductoLocalId = item.ProductoId,
            Cantidad = Math.Max(1, item.Cantidad),
            Personalizacion = item.Personalizacion,
            PrecioUnitario = item.PrecioUnitario,
            UpdatedAt = item.UpdatedAtUtc,
            DeletedAt = item.DeletedAtUtc
        })).ToList();

    private static IReadOnlyList<PedidoItemRow> ToPedidoItemRows(TaliStore store)
        => store.Data.Pedidos.SelectMany(order => order.Items.Where(NeedsUpload).Select(item => new PedidoItemRow
        {
            Id = item.SyncId,
            NegocioId = store.Data.Config.NegocioSyncId,
            PedidoId = order.SyncId,
            ProductoId = FindSyncId(store.Data.Productos, item.ProductoId),
            ProductoLocalId = item.ProductoId,
            Cantidad = Math.Max(1, item.Cantidad),
            Personalizacion = item.Personalizacion,
            PrecioUnitario = item.PrecioUnitario,
            CostoUnitario = item.CostoUnitario,
            UpdatedAt = item.UpdatedAtUtc,
            DeletedAt = item.DeletedAtUtc
        })).ToList();

    private static IReadOnlyList<SolicitudItemRow> ToSolicitudItemRows(TaliStore store)
        => store.Data.Solicitudes.SelectMany(request => request.Items.Where(NeedsUpload).Select(item => new SolicitudItemRow
        {
            Id = item.SyncId,
            NegocioId = store.Data.Config.NegocioSyncId,
            SolicitudPedidoId = request.SyncId,
            ProductoId = FindSyncId(store.Data.Productos, item.ProductoId) ?? "",
            ProductoLocalId = item.ProductoId,
            Cantidad = Math.Max(1, item.Cantidad),
            Personalizacion = item.Personalizacion,
            PrecioUnitario = item.PrecioUnitario,
            UpdatedAt = item.UpdatedAtUtc,
            DeletedAt = item.DeletedAtUtc
        }).Where(row => !string.IsNullOrWhiteSpace(row.ProductoId))).ToList();

    private async Task UploadRowsAsync<TPayload>(TaliStore store, string accessToken, string tableName, IReadOnlyList<TPayload> rows, SyncProgress progress, DateTime syncedAtUtc, IEnumerable<SyncTrackedModel> localRecords, CancellationToken cancellationToken)
    {
        if (authSession.AccessRole is not ("admin" or "operator")) return;
        if (tableName is "usuarios" or "negocios" && authSession.AccessRole != "admin") return;
        if (rows.Count == 0) return;

        var uploadedVersions = localRecords.Where(NeedsUpload).Select(x => (Record: x, Version: x.UpdatedAtUtc)).ToList();
        var endpoint = BuildRestEndpoint(store, $"{tableName}?on_conflict=id");
        using var message = CreateRequest(store, accessToken, HttpMethod.Post, endpoint, rows, "resolution=merge-duplicates,return=minimal");
        using var response = await httpClient.SendAsync(message, cancellationToken);
        await EnsureSuccessAsync(response, $"enviar {tableName}");

        foreach (var item in uploadedVersions.Where(x => x.Record.UpdatedAtUtc == x.Version))
            item.Record.LastSyncedAtUtc = syncedAtUtc;

        progress.UploadedRecords += rows.Count;
    }

    private async Task<IReadOnlyList<TRow>> DownloadBusinessRowsAsync<TRow>(TaliStore store, string accessToken, string tableName, string action, CancellationToken cancellationToken)
    {
        const int pageSize = 1000;
        var result = new List<TRow>();
        for (var offset = 0; ; offset += pageSize)
        {
            var endpoint = BuildRestEndpoint(store, $"{tableName}?negocio_id=eq.{Uri.EscapeDataString(store.Data.Config.NegocioSyncId)}&select=*&order=updated_at.asc,id.asc&limit={pageSize}&offset={offset}");
            var page = await SendAsync<List<TRow>>(store, accessToken, HttpMethod.Get, endpoint, action, cancellationToken) ?? [];
            result.AddRange(page);
            if (page.Count < pageSize) return result;
        }
    }

    private async Task<T?> SendAsync<T>(TaliStore store, string accessToken, HttpMethod method, Uri endpoint, string action, CancellationToken cancellationToken)
    {
        using var message = CreateRequest(store, accessToken, method, endpoint);
        using var response = await httpClient.SendAsync(message, cancellationToken);
        await EnsureSuccessAsync(response, action);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, cancellationToken);
    }

    private static Uri BuildRestEndpoint(TaliStore store, string relativePath)
    {
        var baseUrl = store.Data.Config.SupabaseUrl.TrimEnd('/');
        return new Uri($"{baseUrl}/rest/v1/{relativePath}");
    }

    private static HttpRequestMessage CreateRequest(TaliStore store, string accessToken, HttpMethod method, Uri endpoint, object? body = null, string prefer = "return=minimal", bool pausedReadOnly = false)
    {
        if (store.CloudSyncPaused && !(pausedReadOnly && method == HttpMethod.Get))
            throw new InvalidOperationException("La sincronización permanece en pausa durante la migración.");
        var message = new HttpRequestMessage(method, endpoint);
        var apiKey = store.Data.Config.SupabaseAnonKey.Trim();
        message.Headers.Add("apikey", apiKey);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        message.Headers.Add("Prefer", prefer);

        if (body is not null)
        {
            var json = JsonSerializer.Serialize(body, JsonOptions);
            message.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return message;
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, string action)
    {
        if (response.IsSuccessStatusCode)
            return;

        var details = await response.Content.ReadAsStringAsync();
        if (details.Length > 240)
            details = details[..240];

        throw new InvalidOperationException($"Supabase no permitió {action}. Código {(int)response.StatusCode}: {details}");
    }

    private static async Task TryPersistPartialProgressAsync(TaliStore store)
    {
        try
        {
            await store.SaveAsync();
        }
        catch
        {
            // The original sync failure is more useful to the UI; the next retry remains idempotent.
        }
    }

    private static IEnumerable<T> Pending<T>(IEnumerable<T> records) where T : SyncTrackedModel
        => records.Where(NeedsUpload).ToList();

    private static bool NeedsUpload(SyncTrackedModel model)
        => string.IsNullOrWhiteSpace(model.SyncId) || !model.LastSyncedAtUtc.HasValue || model.UpdatedAtUtc > model.LastSyncedAtUtc.Value;

    private static bool ShouldApplyRemote(SyncTrackedModel local, DateTime remoteUpdatedAtUtc)
    {
        var localChangedSinceSync = !local.LastSyncedAtUtc.HasValue || local.UpdatedAtUtc > local.LastSyncedAtUtc.Value;
        return !localChangedSinceSync || remoteUpdatedAtUtc >= local.UpdatedAtUtc;
    }

    private static bool ApplyRemoteIdentityAndCheck(SyncTrackedModel local, string remoteSyncId, DateTime remoteUpdatedAtUtc, bool remoteDeleted, SyncProgress progress)
    {
        if (!string.IsNullOrWhiteSpace(remoteSyncId))
            local.SyncId = remoteSyncId;
        if (local.DeletedAtUtc.HasValue && !remoteDeleted)
        {
            progress.SkippedLocalNewerRecords++;
            return false;
        }

        if (ShouldApplyRemote(local, remoteUpdatedAtUtc))
            return true;

        progress.SkippedLocalNewerRecords++;
        return false;
    }

    private static void ApplySync(SyncTrackedModel local, BusinessRow row, DateTime syncedAtUtc)
    {
        local.SyncId = row.Id;
        local.UpdatedAtUtc = row.UpdatedAt.UtcDateTime;
        local.DeletedAtUtc = row.DeletedAt?.UtcDateTime;
        local.LastSyncedAtUtc = syncedAtUtc;
    }

    private static T? FindBySyncOrLocalId<T>(IEnumerable<T> rows, string syncId, int? localId, Func<T, int> localIdSelector) where T : SyncTrackedModel
        => rows.FirstOrDefault(x => SameId(x.SyncId, syncId))
            ?? (localId.HasValue ? rows.FirstOrDefault(x => localIdSelector(x) == localId.Value) : null);

    private static string? FindSyncId<T>(IEnumerable<T> rows, int localId) where T : SyncTrackedModel
        => rows.FirstOrDefault(x => (int)(x.GetType().GetProperty("Id")?.GetValue(x) ?? 0) == localId)?.SyncId;

    private static int ResolveLocalId<T>(IEnumerable<T> rows, string? syncId, int? localId, Func<T, int> localIdSelector) where T : SyncTrackedModel
        => ResolveOptionalLocalId(rows, syncId, localId, localIdSelector) ?? 0;

    private static int? ResolveOptionalLocalId<T>(IEnumerable<T> rows, string? syncId, int? localId, Func<T, int> localIdSelector) where T : SyncTrackedModel
    {
        var bySync = rows.FirstOrDefault(x => !string.IsNullOrWhiteSpace(syncId) && SameId(x.SyncId, syncId));
        if (bySync is not null) return localIdSelector(bySync);
        if (localId.HasValue && rows.Any(x => localIdSelector(x) == localId.Value)) return localId.Value;
        return null;
    }

    private static int LocalIdOrNext<T>(int? requestedLocalId, IEnumerable<T> rows, Func<T, int> localIdSelector, TaliStore store)
    {
        if (requestedLocalId.HasValue && requestedLocalId.Value > 0 && rows.All(x => localIdSelector(x) != requestedLocalId.Value))
            return requestedLocalId.Value;

        return store.NextId(rows, localIdSelector);
    }

    private static bool SameId(string? left, string? right)
        => !string.IsNullOrWhiteSpace(left) && !string.IsNullOrWhiteSpace(right) && string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static string? EmptyToNull(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private async Task<List<BackupIdentityRow>> DownloadBackupMovementIdentitiesAsync(TaliStore store, string accessToken, string businessFilter, bool supportsMovementState, CancellationToken cancellationToken)
        => await SendAsync<List<BackupIdentityRow>>(store, accessToken, HttpMethod.Get,
            BuildRestEndpoint(store, $"movimientos_financieros?negocio_id=eq.{businessFilter}&select=id,local_id,updated_at,deleted_at{(supportsMovementState ? ",estado" : "")}"),
            "consultar movimientos existentes", cancellationToken) ?? [];

    private static Dictionary<string, BackupIdentityRow> ToRowsById(IEnumerable<BackupIdentityRow> rows)
        => rows.Where(x => !string.IsNullOrWhiteSpace(x.Id))
            .GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase);

    private static Dictionary<int, BackupIdentityRow> ToRowsByLocalId(IEnumerable<BackupIdentityRow> rows)
        => rows.Where(x => x.LocalId.HasValue)
            .GroupBy(x => x.LocalId!.Value)
            .ToDictionary(x => x.Key, x => x.First());

    private static int MarkLocalBackupMovementsRegistered(
        TaliStore store,
        IEnumerable<MovimientoFinanciero> backupMovements,
        IReadOnlyDictionary<string, BackupIdentityRow> rowsById,
        IReadOnlyDictionary<int, BackupIdentityRow> rowsByLocalId,
        DateTime syncedAtUtc)
    {
        var marked = 0;
        foreach (var backupMovement in backupMovements)
        {
            var registered = rowsById.TryGetValue(backupMovement.SyncId, out var byId)
                ? byId
                : rowsByLocalId.TryGetValue(backupMovement.Id, out var byLocalId) ? byLocalId : null;
            if (registered is null)
                continue;

            var local = store.Data.Movimientos.FirstOrDefault(x => SameId(x.SyncId, backupMovement.SyncId))
                ?? store.Data.Movimientos.FirstOrDefault(x => x.Id == backupMovement.Id);
            if (local is null)
            {
                local = new MovimientoFinanciero
                {
                    Id = store.Data.Movimientos.Any(x => x.Id == backupMovement.Id)
                        ? store.NextId(store.Data.Movimientos, x => x.Id)
                        : backupMovement.Id,
                    Tipo = backupMovement.Tipo,
                    Estado = registered.Estado ?? backupMovement.Estado,
                    Categoria = backupMovement.Categoria,
                    Monto = backupMovement.Monto,
                    Fecha = backupMovement.Fecha,
                    PedidoId = backupMovement.PedidoId,
                    ExtraJson = backupMovement.ExtraJson, Descripcion = backupMovement.Descripcion,
                    SyncId = string.IsNullOrWhiteSpace(registered.Id) ? backupMovement.SyncId : registered.Id,
                    UpdatedAtUtc = registered.UpdatedAt?.UtcDateTime ?? backupMovement.UpdatedAtUtc,
                    DeletedAtUtc = registered.DeletedAt?.UtcDateTime ?? backupMovement.DeletedAtUtc,
                    LastSyncedAtUtc = syncedAtUtc
                };
                store.Data.Movimientos.Add(local);
                marked++;
                continue;
            }

            if (local.DeletedAtUtc.HasValue || local.Estado == "Cancelado" || local.UpdatedAtUtc > backupMovement.UpdatedAtUtc)
                continue;
            if (!string.IsNullOrWhiteSpace(registered.Id))
                local.SyncId = registered.Id;
            local.DeletedAtUtc = registered.DeletedAt?.UtcDateTime ?? local.DeletedAtUtc;
            local.Estado = registered.Estado ?? local.Estado;
            local.LastSyncedAtUtc = syncedAtUtc;
            if (registered.UpdatedAt.HasValue && registered.UpdatedAt.Value.UtcDateTime > local.UpdatedAtUtc)
                local.UpdatedAtUtc = registered.UpdatedAt.Value.UtcDateTime;
            marked++;
        }

        return marked;
    }

    private sealed class SyncProgress
    {
        public int UploadedRecords { get; set; }
        public int DownloadedRecords { get; set; }
        public int DownloadedRequests { get; set; }
        public int SkippedLocalNewerRecords { get; set; }
    }

    private sealed class BackupIdentityRow
    {
        public string Id { get; set; } = "";
        public int? LocalId { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
        public DateTimeOffset? DeletedAt { get; set; }
        public string? Estado { get; set; }
    }

    private abstract class BusinessRow
    {
        public string Id { get; set; } = "";
        public string NegocioId { get; set; } = "";
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? LocalId { get; set; }
        public DateTimeOffset UpdatedAt { get; set; }
        public DateTimeOffset? DeletedAt { get; set; }
    }

    private sealed class NegocioRow
    {
        public string Id { get; set; } = "";
        public string Nombre { get; set; } = "TALI";
        public string Duena { get; set; } = "Tali";
        public string Moneda { get; set; } = "COP";
        public DateTimeOffset UpdatedAt { get; set; }
        public DateTimeOffset? DeletedAt { get; set; }
    }

    private sealed class UsuarioRow : BusinessRow
    {
        public string Nombre { get; set; } = "Tali";
        public string Rol { get; set; } = "Dueña";
        public string? Email { get; set; }
    }

    private sealed class ProductoRow : BusinessRow
    {
        public string Nombre { get; set; } = "";
        public string Categoria { get; set; } = "mediana";
        public decimal CostoProduccion { get; set; }
        public decimal PrecioSugerido { get; set; }
        public decimal PrecioMayorista { get; set; }
        public string FotoUrl { get; set; } = "";
        public bool Activo { get; set; }
    }

    private sealed class ClienteRow : BusinessRow
    {
        public string Nombre { get; set; } = "";
        public string Telefono { get; set; } = "";
        public string Notas { get; set; } = "";
        public DateTime FechaAlta { get; set; }
    }

    private sealed class PresupuestoRow : BusinessRow
    {
        public string? ClienteId { get; set; }
        public int? ClienteLocalId { get; set; }
        public DateTime Fecha { get; set; }
        public string Estado { get; set; } = "Borrador";
        public string TipoVenta { get; set; } = "Detal";
        public decimal Total { get; set; }
        public decimal MargenEstimado { get; set; }
        public decimal Descuento { get; set; }
        public string Notas { get; set; } = "";
    }

    private sealed class PresupuestoItemRow : BusinessRow
    {
        public string PresupuestoId { get; set; } = "";
        public string? ProductoId { get; set; }
        public int? ProductoLocalId { get; set; }
        public int Cantidad { get; set; } = 1;
        public string Personalizacion { get; set; } = "";
        public decimal PrecioUnitario { get; set; }
    }

    private sealed class PedidoRow : BusinessRow
    {
        public string? PresupuestoId { get; set; }
        public int? PresupuestoLocalId { get; set; }
        public string? ClienteId { get; set; }
        public int? ClienteLocalId { get; set; }
        public DateTime FechaCreacion { get; set; }
        public DateTime FechaCompromiso { get; set; }
        public string Estado { get; set; } = "Confirmado";
        public string TipoVenta { get; set; } = "Detal";
        public decimal Total { get; set; }
        public decimal Anticipo { get; set; }
        public decimal SaldoPendiente { get; set; }
        public decimal Descuento { get; set; }
    }

    private sealed class PedidoItemRow : BusinessRow
    {
        public string PedidoId { get; set; } = "";
        public string? ProductoId { get; set; }
        public int? ProductoLocalId { get; set; }
        public int Cantidad { get; set; } = 1;
        public string Personalizacion { get; set; } = "";
        public decimal PrecioUnitario { get; set; }
        public decimal CostoUnitario { get; set; }
    }

    private sealed class SolicitudRow : BusinessRow
    {
        public string PublicRequestToken { get; set; } = Guid.NewGuid().ToString("N");
        public string ClienteNombre { get; set; } = "";
        public string ClienteTelefono { get; set; } = "";
        public string ClienteEmail { get; set; } = "";
        public string ProductoSolicitado { get; set; } = "";
        public string Personalizacion { get; set; } = "";
        public int Cantidad { get; set; } = 1;
        public string Estado { get; set; } = "Pendiente";
        public string NotasCliente { get; set; } = "";
        public string NotasGestion { get; set; } = "";
        public string? PedidoConvertidoId { get; set; }
        public int? PedidoConvertidoLocalId { get; set; }
        public DateTimeOffset FechaSolicitud { get; set; }
    }

    private sealed class SolicitudItemRow : BusinessRow
    {
        public string SolicitudPedidoId { get; set; } = "";
        public string ProductoId { get; set; } = "";
        public int? ProductoLocalId { get; set; }
        public int Cantidad { get; set; } = 1;
        public string Personalizacion { get; set; } = "";
        public decimal PrecioUnitario { get; set; }
    }

    private sealed class MovimientoRow : BusinessRow
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? ExtraJson { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? CuentaPorPagarId { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Estado { get; set; }
        public string Tipo { get; set; } = "Ingreso";
        public string Categoria { get; set; } = "Venta";
        public decimal Monto { get; set; }
        public DateTime Fecha { get; set; }
        public string? PedidoId { get; set; }
        public int? PedidoLocalId { get; set; }
        public string Descripcion { get; set; } = "";
    }
}
