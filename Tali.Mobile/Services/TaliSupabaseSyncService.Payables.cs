using System.Net.Http;
using System.Text.Json;
using Tali.Mobile.Models;

namespace Tali.Mobile.Services;

public sealed partial class TaliSupabaseSyncService
{
    private bool _financeSchema;
    private async Task<bool> SupportsFinanceSchemaAsync(TaliStore store, string token, CancellationToken cancellationToken)
    {
        foreach (var table in new[] { "proveedores", "cuentas_por_pagar", "movimientos_financieros" })
        {
            using var request = CreateRequest(store, token, HttpMethod.Get, BuildRestEndpoint(store, $"{table}?select=extra_json&limit=0"));
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return false;
        }
        return true;
    }
    private static bool HasPendingPayables(TaliStore store)
        => store.Data.Proveedores.Any(NeedsUpload) || store.Data.CuentasPorPagar.Any(NeedsUpload) ||
            store.Data.Movimientos.Any(x => x.CuentaPorPagarId.HasValue && NeedsUpload(x));

    private async Task<bool> SupportsPayablesAsync(TaliStore store, string token, CancellationToken cancellationToken)
    {
        foreach (var path in new[] { "proveedores?select=id&limit=0", "cuentas_por_pagar?select=id&limit=0", "movimientos_financieros?select=cuenta_por_pagar_id&limit=0" })
        {
            using var request = CreateRequest(store, token, HttpMethod.Get, BuildRestEndpoint(store, path));
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode) continue;
            var error = await response.Content.ReadAsStringAsync(cancellationToken);
            if (error.Contains("PGRST205", StringComparison.Ordinal) || error.Contains("42P01", StringComparison.Ordinal) ||
                error.Contains("42703", StringComparison.Ordinal) || error.Contains("PGRST204", StringComparison.Ordinal)) return false;
            await EnsureSuccessAsync(response, "validar cuentas por pagar");
        }
        return true;
    }

    private async Task<string?> SyncPayablesAsync(TaliStore store, string token, SyncProgress progress, DateTime syncedAt, CancellationToken cancellationToken)
    {
        try
        {
            var suppliers = await DownloadBusinessRowsAsync<SupplierRow>(store, token, "proveedores", "recibir proveedores", cancellationToken);
            foreach (var row in suppliers)
            {
                // New domains use UUID identity only: local integer IDs may collide across devices.
                var current = store.Data.Proveedores.FirstOrDefault(x => SameId(x.SyncId, row.Id));
                if (current is null) { current = new Proveedor { Id = store.NextId(store.Data.Proveedores, x => x.Id), SyncId = row.Id }; store.Data.Proveedores.Add(current); }
                else if (NeedsUpload(current) || (current.DeletedAtUtc.HasValue && !row.DeletedAt.HasValue)) { progress.SkippedLocalNewerRecords++; continue; }
                current.ExtraJson = row.ExtraJson ?? current.ExtraJson; current.Nombre = row.Nombre; current.Telefono = row.Telefono; current.Notas = row.Notas; current.Activo = row.Activo;
                ApplySync(current, row, syncedAt); progress.DownloadedRecords++;
            }
            var pendingSuppliers = Pending(store.Data.Proveedores).ToList();
            await UploadRowsAsync(store, token, "proveedores", pendingSuppliers.Select(x => new SupplierRow
            { Id = x.SyncId, NegocioId = store.Data.Config.NegocioSyncId, LocalId = null, Nombre = x.Nombre, Telefono = x.Telefono,
                ExtraJson = _financeSchema ? x.ExtraJson : null, Notas = x.Notas, Activo = x.Activo, UpdatedAt = x.UpdatedAtUtc, DeletedAt = x.DeletedAtUtc }).ToList(), progress, syncedAt, pendingSuppliers, cancellationToken);

            var accounts = await DownloadBusinessRowsAsync<PayableRow>(store, token, "cuentas_por_pagar", "recibir cuentas por pagar", cancellationToken);
            foreach (var row in accounts)
            {
                var supplier = store.Data.Proveedores.FirstOrDefault(x => SameId(x.SyncId, row.ProveedorId));
                if (supplier is null) return "No se encontró un proveedor de una cuenta remota. Los datos locales se conservaron; vuelve a sincronizar.";
                var current = store.Data.CuentasPorPagar.FirstOrDefault(x => SameId(x.SyncId, row.Id));
                if (current is null) { current = new CuentaPorPagar { Id = store.NextId(store.Data.CuentasPorPagar, x => x.Id), SyncId = row.Id }; store.Data.CuentasPorPagar.Add(current); }
                else if (NeedsUpload(current) || (current.DeletedAtUtc.HasValue && !row.DeletedAt.HasValue) || (current.Estado == "Cancelada" && row.Estado != "Cancelada"))
                { progress.SkippedLocalNewerRecords++; continue; }
                current.ExtraJson = row.ExtraJson ?? current.ExtraJson; current.ProveedorId = supplier.Id; current.Referencia = row.Referencia; current.Concepto = row.Concepto; current.Categoria = row.Categoria;
                current.Fecha = row.Fecha.Date; current.FechaVencimiento = row.FechaVencimiento.Date; current.Total = row.Total; current.Estado = row.Estado; current.Notas = row.Notas;
                ApplySync(current, row, syncedAt); progress.DownloadedRecords++;
            }
            var pendingAccounts = Pending(store.Data.CuentasPorPagar).ToList();
            // Admit actual offline payments before publishing their parent's terminal cancellation.
            // A never-synced parent must first exist as active; do NOT acknowledge that staging state.
            var deferredClosures = pendingAccounts.Where(x => x.Estado == "Cancelada" && store.PayablePayments(x)
                .Any(p => NeedsUpload(p) && !p.DeletedAtUtc.HasValue && p.Estado != "Cancelado")).ToHashSet();
            var uploadAccounts = pendingAccounts.Where(x => !deferredClosures.Contains(x) || !x.LastSyncedAtUtc.HasValue).ToList();
            var payload = uploadAccounts.Select(x => PayablePayload(store, x, deferredClosures.Contains(x) ? "Activa" : x.Estado)).ToList();
            await UploadRowsAsync(store, token, "cuentas_por_pagar", payload, progress, syncedAt,
                pendingAccounts.Where(x => !deferredClosures.Contains(x)), cancellationToken);
            return null;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            return $"Cuentas por pagar pendientes: {error.Message} Los cambios no confirmados se conservaron localmente. Revisa el conflicto y vuelve a sincronizar.";
        }
    }

    private async Task<string?> UploadMovementBatchesAsync(TaliStore store, string token, bool supportsState, bool supportsPayables,
        string? warning, SyncProgress progress, DateTime syncedAt, CancellationToken cancellationToken)
    {
        var ordinary = Pending(store.Data.Movimientos).Where(x => !x.CuentaPorPagarId.HasValue && (supportsState || x.Estado != "Cancelado" || x.DeletedAtUtc.HasValue)).ToList();
        await UploadRowsAsync(store, token, "movimientos_financieros", ordinary.Select(x => MovementPayload(store, x, supportsState, supportsPayables)).ToList(),
            progress, syncedAt, ordinary, cancellationToken);
        if (!supportsPayables || warning is not null) return warning;
        var payments = Pending(store.Data.Movimientos).Where(x => x.CuentaPorPagarId.HasValue).ToList();
        try
        {
            await UploadRowsAsync(store, token, "movimientos_financieros", payments.Select(x => MovementPayload(store, x, supportsState, true)).ToList(),
                progress, syncedAt, payments, cancellationToken);
            var closures = Pending(store.Data.CuentasPorPagar).Where(x => x.Estado == "Cancelada").ToList();
            await UploadRowsAsync(store, token, "cuentas_por_pagar", closures.Select(x => PayablePayload(store, x, x.Estado)).ToList(),
                progress, syncedAt, closures, cancellationToken);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            return $"Pago a proveedor pendiente: {error.Message} No se confirmó el pago en la nube. Sincroniza para revisar otros pagos y cancela únicamente el registro erróneo; no repitas el pago real.";
        }
        return null;
    }

    private Dictionary<string, object?> MovementPayload(TaliStore store, MovimientoFinanciero item, bool supportsState, bool supportsPayables)
    {
        var row = new MovimientoRow
        {
            ExtraJson = _financeSchema ? item.ExtraJson : null, Id = item.SyncId, NegocioId = store.Data.Config.NegocioSyncId, LocalId = item.CuentaPorPagarId.HasValue ? null : item.Id,
            Tipo = item.Tipo, Estado = supportsState ? item.Estado : null, Categoria = item.Categoria, Monto = item.Monto, Fecha = item.Fecha.Date,
            PedidoId = item.PedidoId.HasValue ? FindSyncId(store.Data.Pedidos, item.PedidoId.Value) : null, PedidoLocalId = item.PedidoId,
            Descripcion = item.Descripcion, UpdatedAt = item.UpdatedAtUtc, DeletedAt = item.DeletedAtUtc
        };
        var payload = JsonSerializer.SerializeToElement(row, JsonOptions).EnumerateObject().ToDictionary(x => x.Name, x => (object?)x.Value.Clone());
        // Every row in the same PostgREST batch must contain identical property keys, including null links.
        if (supportsPayables)
            payload["cuenta_por_pagar_id"] = item.CuentaPorPagarId.HasValue
                ? store.Data.CuentasPorPagar.FirstOrDefault(x => x.Id == item.CuentaPorPagarId.Value)?.SyncId ?? throw new InvalidOperationException("Falta la cuenta de un pago local; no se enviará como egreso sin vínculo.")
                : null;
        return payload;
    }

    private PayableRow PayablePayload(TaliStore store, CuentaPorPagar item, string state) => new()
    {
        ExtraJson = _financeSchema ? item.ExtraJson : null, Id = item.SyncId, NegocioId = store.Data.Config.NegocioSyncId, LocalId = null,
        ProveedorId = store.Data.Proveedores.FirstOrDefault(x => x.Id == item.ProveedorId)?.SyncId
            ?? throw new InvalidOperationException("Falta el proveedor de una cuenta local."),
        Referencia = item.Referencia, Concepto = item.Concepto, Categoria = item.Categoria, Fecha = item.Fecha.Date,
        FechaVencimiento = item.FechaVencimiento.Date, Total = item.Total, Estado = state, Notas = item.Notas,
        UpdatedAt = item.UpdatedAtUtc, DeletedAt = item.DeletedAtUtc
    };

    private static int? ResolvePayableLocalId(TaliStore store, string? syncId)
        => string.IsNullOrWhiteSpace(syncId) ? null : store.Data.CuentasPorPagar.FirstOrDefault(x => SameId(x.SyncId, syncId))?.Id;

    private sealed class SupplierRow : BusinessRow
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? ExtraJson { get; set; }

        public string Nombre { get; set; } = "";
        public string Telefono { get; set; } = "";
        public string Notas { get; set; } = "";
        public bool Activo { get; set; } = true;
    }
    private sealed class PayableRow : BusinessRow
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? ExtraJson { get; set; }

        public string ProveedorId { get; set; } = "";
        public string Referencia { get; set; } = "";
        public string Concepto { get; set; } = "";
        public string Categoria { get; set; } = "";
        public DateTime Fecha { get; set; }
        public DateTime FechaVencimiento { get; set; }
        public decimal Total { get; set; }
        public string Estado { get; set; } = "Activa";
        public string Notas { get; set; } = "";
    }
}
