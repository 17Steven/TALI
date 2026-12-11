using System.Text.Json;
using Tali.Mobile.Models;
using Tali.Mobile.Services;

internal static class BackupRoundTripRegression
{
    internal static async Task RunAsync(Action<bool, string> check, string root)
    {
        FileSystem.AppDataDirectory = Path.Combine(root, "backup-source");
        var source = new TaliStore();
        await source.LoadAsync();
        source.Data.Config.Negocio = "Synthetic backup business";
        source.Data.Clientes.Add(new Cliente { Id = 1, Nombre = "Synthetic customer", Notas = "Edited notes" });
        source.Data.Productos.Add(new Producto { Id = 1, Nombre = "Synthetic product", CostoProduccion = 12.25m, PrecioSugerido = 30.50m });
        source.Data.Presupuestos.Add(new Presupuesto
        {
            Id = 1, ClienteId = 1, Estado = "Aceptado", Total = 61m,
            Items = [new() { ProductoId = 1, Cantidad = 2, PrecioUnitario = 30.50m, Personalizacion = "Blue" }]
        });
        source.Data.Pedidos.Add(new Pedido
        {
            Id = 1, ClienteId = 1, PresupuestoId = 1, Total = 61m, Anticipo = 20m, SaldoPendiente = 41m,
            Items = [new() { ProductoId = 1, Cantidad = 2, PrecioUnitario = 30.50m, CostoUnitario = 12.25m, Personalizacion = "Blue" }]
        });
        source.AddMovimiento("Ingreso", "Anticipo", 20m, 1, "Synthetic deposit");
        var backupPath = await source.CreateBackupAsync();
        var backupJson = await File.ReadAllTextAsync(backupPath);
        var snapshot = JsonSerializer.Deserialize<TaliState>(backupJson)!;
        check(snapshot.Pedidos.Single().Items.Single().Personalizacion == "Blue"
            && snapshot.Presupuestos.Single().Items.Single().Cantidad == 2,
            "backup export includes nested sale details");

        // Exercise the existing first-load JSON migration, not a user-facing restore command.
        FileSystem.AppDataDirectory = Path.Combine(root, "backup-destination");
        Directory.CreateDirectory(FileSystem.AppDataDirectory);
        var inputPath = Path.Combine(FileSystem.AppDataDirectory, "tali-data.json");
        await File.WriteAllTextAsync(inputPath, backupJson);
        var migrated = new TaliStore();
        await migrated.LoadAsync();
        var reloaded = new TaliStore();
        await reloaded.LoadAsync();
        check(reloaded.Data.Config.Negocio == snapshot.Config.Negocio
            && reloaded.Data.Clientes.Single().Notas == "Edited notes",
            "backup migration and SQLite reload preserve business and customer edits");
        var order = reloaded.Data.Pedidos.Single();
        check(order.ClienteId == reloaded.Data.Clientes.Single().Id
            && order.PresupuestoId == reloaded.Data.Presupuestos.Single().Id
            && order.Items.Single().ProductoId == reloaded.Data.Productos.Single().Id,
            "backup migration preserves customer quote order and product links");
        check(order.Items.Single().CostoUnitario == 12.25m && order.Total == 61m
            && order.Anticipo == 20m && order.SaldoPendiente == 41m
            && reloaded.GetFinancialTotals().Income == 20m && reloaded.OutstandingBalance == 41m,
            "backup migration preserves decimal costs cash and receivables");
        check(order.SyncId == snapshot.Pedidos.Single().SyncId
            && order.Items.Single().SyncId == snapshot.Pedidos.Single().Items.Single().SyncId
            && reloaded.Data.Movimientos.Single().SyncId == snapshot.Movimientos.Single().SyncId,
            "backup migration preserves sync identities including nested items");
        check(!File.Exists(inputPath) && File.Exists(Path.Combine(FileSystem.AppDataDirectory, "tali-data-migrated.json")),
            "backup migration retains the input as an archived JSON file");
        await File.WriteAllTextAsync(inputPath, JsonSerializer.Serialize(new TaliState()));
        var existing = new TaliStore();
        await existing.LoadAsync();
        check(existing.Data.Pedidos.Single().SyncId == order.SyncId && existing.GetFinancialTotals().Income == 20m,
            "existing SQLite business is not overwritten by a later legacy JSON file");
    }
}
