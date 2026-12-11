using System.Text.Json;
using Tali.Mobile.Models;

namespace Tali.Mobile.Services;

public sealed partial class TaliStore
{
    private readonly SemaphoreSlim _backupRestoreLock = new(1, 1);

    public async Task<(int Restored, string RecoveryPath)> RestoreMissingBackupAsync(TaliState backup)
    {
        await _backupRestoreLock.WaitAsync();
        try
        {
            // Isolate the imported object and the candidate from the live state.
            using var input = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(backup));
            var imported = await ReadBackupAsync(input);
            var candidate = JsonSerializer.Deserialize<TaliState>(JsonSerializer.Serialize(Data))!;
            var count = 0;
            void Merge<T>(List<T> current, List<T> incoming, Func<T, int> id) where T : SyncTrackedModel
            {
                foreach (var record in incoming)
                {
                    var sameIdentity = current.FirstOrDefault(x => Guid.Parse(x.SyncId) == Guid.Parse(record.SyncId));
                    if (sameIdentity is not null)
                    {
                        if (id(sameIdentity) != id(record))
                            throw new InvalidDataException("El respaldo usa identificadores locales incompatibles. No se cambió ningún registro.");
                        continue; // Includes current tombstones: never resurrect deleted records.
                    }
                    if (current.Any(x => id(x) == id(record)))
                        throw new InvalidDataException("Un identificador del respaldo pertenece a otro registro en este celular. No se cambió ningún registro.");
                    current.Add(record);
                    count++;
                }
            }
            Merge(candidate.Productos, imported.Productos, x => x.Id);
            Merge(candidate.Clientes, imported.Clientes, x => x.Id);
            Merge(candidate.Presupuestos, imported.Presupuestos, x => x.Id);
            Merge(candidate.Pedidos, imported.Pedidos, x => x.Id);
            Merge(candidate.Movimientos, imported.Movimientos, x => x.Id);
            Merge(candidate.Solicitudes, imported.Solicitudes, x => x.Id);
            Merge(candidate.Usuarios, imported.Usuarios, x => x.Id);
            Merge(candidate.Proveedores, imported.Proveedores, x => x.Id);
            Merge(candidate.CuentasPorPagar, imported.CuentasPorPagar, x => x.Id);
            var existingMovementIds = Data.Movimientos.Select(x => x.SyncId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (candidate.Movimientos.Any(x => !existingMovementIds.Contains(x.SyncId)
                && ((x.PedidoId.HasValue && Data.Pedidos.Any(p => p.Id == x.PedidoId.Value))
                    || (x.CuentaPorPagarId.HasValue && Data.CuentasPorPagar.Any(p => p.Id == x.CuentaPorPagarId.Value)))))
                throw new InvalidDataException("El respaldo agrega pagos a un pedido o cuenta que ya existe. Requiere revisión para conservar sus saldos actuales; no se cambió ningún registro.");
            ValidateBackup(candidate);
            await PauseCloudSyncAsync();
            if (count == 0) return (0, "");

            var directory = Path.Combine(FileSystem.AppDataDirectory, "restore-history");
            Directory.CreateDirectory(directory);
            var recoveryPath = Path.Combine(directory, $"before-restore-{Guid.NewGuid():N}.json");
            await File.WriteAllTextAsync(recoveryPath, JsonSerializer.Serialize(Data, _jsonOptions));
            var previous = Data;
            try
            {
                Data = candidate;
                await SaveAsync(); // Existing SQLite transaction commits all tables together.
            }
            catch
            {
                Data = previous;
                throw;
            }
            return (count, recoveryPath);
        }
        finally { _backupRestoreLock.Release(); }
    }

    public async Task<TaliState> ReadBackupAsync(Stream stream)
    {
        const int limit = 10 * 1024 * 1024;
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk)) > 0)
        {
            if (buffer.Length + read > limit)
                throw new InvalidDataException("El respaldo supera el límite de 10 MB.");
            buffer.Write(chunk, 0, read);
        }

        try
        {
            using var document = JsonDocument.Parse(buffer.ToArray());
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Config", out var config)
                || config.ValueKind != JsonValueKind.Object
                || !config.TryGetProperty("NegocioSyncId", out var business)
                || business.ValueKind != JsonValueKind.String
                || !Guid.TryParse(business.GetString(), out var businessId)
                || !Guid.TryParse(Data.Config.NegocioSyncId, out var currentBusiness) || businessId != currentBusiness)
                throw new InvalidDataException("El archivo no identifica el mismo negocio que este celular.");
            foreach (var name in new[] { "Productos", "Clientes", "Presupuestos", "Pedidos", "Movimientos" })
                if (!root.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array)
                    throw new InvalidDataException("El archivo no contiene un respaldo completo de TALI.");
            void CheckIdentity(JsonElement row)
            {
                if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("SyncId", out var identity)
                    || identity.ValueKind != JsonValueKind.String || !Guid.TryParse(identity.GetString(), out _))
                    throw new InvalidDataException("El respaldo contiene registros sin identidad de sincronización válida.");
                if (row.TryGetProperty("Items", out var items) && items.ValueKind == JsonValueKind.Array)
                    foreach (var item in items.EnumerateArray()) CheckIdentity(item);
            }
            foreach (var name in new[] { "Productos", "Clientes", "Presupuestos", "Pedidos", "Movimientos", "Solicitudes", "Usuarios", "Proveedores", "CuentasPorPagar" })
                if (root.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array)
                    foreach (var row in list.EnumerateArray()) CheckIdentity(row);
            var state = root.Deserialize<TaliState>()!;
            ValidateBackup(state);
            return state;
        }
        catch (JsonException)
        {
            throw new InvalidDataException("El archivo no es un respaldo JSON válido de TALI.");
        }
    }

    private static void ValidateBackup(TaliState state)
    {
        void Require(bool condition)
        {
            if (!condition) throw new InvalidDataException("El respaldo contiene registros duplicados, importes inválidos o relaciones incompletas.");
        }
        void Records<T>(List<T>? items, Func<T, int> id) where T : SyncTrackedModel
        {
            if (items is null || items.Any(x => x is null))
                throw new InvalidDataException("El respaldo contiene listas o registros nulos.");
            Require(items.All(x => id(x) > 0) && items.Select(id).Distinct().Count() == items.Count);
            Require(items.All(x => Guid.TryParse(x.SyncId, out _))
                && items.Select(x => Guid.Parse(x.SyncId)).Distinct().Count() == items.Count);
        }
        Records(state.Productos, x => x.Id); Records(state.Clientes, x => x.Id);
        Records(state.Presupuestos, x => x.Id); Records(state.Pedidos, x => x.Id);
        Records(state.Movimientos, x => x.Id); Records(state.Solicitudes, x => x.Id);
        Records(state.Usuarios, x => x.Id); Records(state.Proveedores, x => x.Id);
        Records(state.CuentasPorPagar, x => x.Id);
        Require(state.Presupuestos.All(x => x.Items is not null && x.Items.All(i => i is not null))
            && state.Pedidos.All(x => x.Items is not null && x.Items.All(i => i is not null))
            && state.Solicitudes.All(x => x.Items is not null && x.Items.All(i => i is not null)));
        var tracked = SyncTrackedRecords(state).ToList();
        Require(tracked.All(x => Guid.TryParse(x.SyncId, out _)));
        foreach (var group in new IEnumerable<SyncTrackedModel>[]
        {
            state.Presupuestos.SelectMany(x => x.Items), state.Pedidos.SelectMany(x => x.Items), state.Solicitudes.SelectMany(x => x.Items)
        }) Require(group.Select(x => Guid.Parse(x.SyncId)).Distinct().Count() == group.Count());
        var products = state.Productos.Select(x => x.Id).ToHashSet();
        var customers = state.Clientes.Select(x => x.Id).ToHashSet();
        var quotes = state.Presupuestos.Select(x => x.Id).ToHashSet();
        var orders = state.Pedidos.Select(x => x.Id).ToHashSet();
        var suppliers = state.Proveedores.Select(x => x.Id).ToHashSet();
        var payables = state.CuentasPorPagar.Select(x => x.Id).ToHashSet();
        Require(state.Productos.All(x => x.CostoProduccion >= 0 && x.PrecioSugerido >= 0 && x.PrecioMayorista >= 0));
        Require(state.Presupuestos.All(x => customers.Contains(x.ClienteId) && x.Total >= 0 && x.Descuento >= 0
            && x.Items.All(i => products.Contains(i.ProductoId) && i.Cantidad > 0 && i.PrecioUnitario >= 0)));
        Require(state.Pedidos.All(x => customers.Contains(x.ClienteId) && (!x.PresupuestoId.HasValue || quotes.Contains(x.PresupuestoId.Value))
            && x.Total >= 0 && x.Anticipo >= 0 && x.SaldoPendiente >= 0 && x.Descuento >= 0
            && x.Items.All(i => products.Contains(i.ProductoId) && i.Cantidad > 0 && i.PrecioUnitario >= 0 && i.CostoUnitario >= 0)));
        Require(state.Pedidos.Where(x => x.PresupuestoId.HasValue).GroupBy(x => x.PresupuestoId).All(x => x.Count() == 1));
        Require(state.Movimientos.All(x => x.Monto >= 0 && x.Tipo is "Ingreso" or "Egreso" && x.Estado is "Activo" or "Cancelado"
            && (!x.PedidoId.HasValue || orders.Contains(x.PedidoId.Value))
            && (!x.CuentaPorPagarId.HasValue || payables.Contains(x.CuentaPorPagarId.Value))));
        Require(state.CuentasPorPagar.All(x => suppliers.Contains(x.ProveedorId) && x.Total >= 0));
        foreach (var supplier in state.Proveedores.Where(x => x.ExtraJson.Length > 0))
        {
            var info = FinanceDetails.Read(supplier.ExtraJson);
            Require(info.Kind is "Card" or "Recurring" && info.CreditLimit is null or > 0 &&
                info.MonthlyRate >= 0 && info.MonthlyRate <= 100 && info.CutDay is null or >= 1 and <= 31 && info.PayDay is null or >= 1 and <= 31);
            if (info.Kind == "Recurring") Require(info.Start.Year >= 2000 && info.Start.Year <= 2100 && info.EveryMonths >= 1 && info.EveryMonths <= 12 && info.Amount is null or > 0);
        }
        foreach (var movement in state.Movimientos.Where(x => x.ExtraJson.Length > 0))
        {
            var info = FinanceDetails.Read(movement.ExtraJson);
            Require(info.Kind == "Sale" && info.Lines is not null && info.Lines.Count > 0 &&
                info.Lines.All(x => x is not null && Guid.TryParse(x.ProductId, out _) && x.Quantity > 0 && x.UnitPrice > 0) &&
                RoundMoney(info.Lines.Sum(x => x.Quantity * x.UnitPrice)) == movement.Monto && movement.Tipo == "Ingreso");
        }
        foreach (var account in state.CuentasPorPagar.Where(x => x.ExtraJson.Length > 0))
        {
            var info = FinanceDetails.Read(account.ExtraJson);
            Require(info.Kind is "Installment" or "RecurringPeriod");
            if (info.Kind == "Installment") Require(info.Principal >= 0 && info.Interest >= 0 && info.Principal + info.Interest == account.Total &&
                info.Installment >= 1 && info.Installment <= info.Installments && info.Installments <= 120 && Guid.TryParse(info.PurchaseId, out _));
        }
        Require(state.Solicitudes.All(x => (!x.PedidoConvertidoId.HasValue || orders.Contains(x.PedidoConvertidoId.Value))
            && x.Items.All(i => products.Contains(i.ProductoId) && i.Cantidad > 0 && i.PrecioUnitario >= 0)));
    }
}
