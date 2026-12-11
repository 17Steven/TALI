using System.Text.Json;
using System.Text.Json.Nodes;
using Tali.Mobile.Models;
using Tali.Mobile.Services;

internal static class RestoreBackupRegression
{
    internal static async Task RunAsync(Action<bool, string> check, string root)
    {
        FileSystem.AppDataDirectory = Path.Combine(root, "restore-missing");
        var store = new TaliStore();
        await store.LoadAsync();
        var customer = new Cliente { Id = 1, Nombre = "Current customer", Notas = "Current edit" };
        store.Data.Clientes.Add(customer);
        var product = new Producto { Id = 1, Nombre = "Deleted product", DeletedAtUtc = DateTime.UtcNow, Activo = false };
        store.Data.Productos.Add(product);
        await store.SaveAsync();
        var original = JsonSerializer.Serialize(store.Data);
        var backup = JsonSerializer.Deserialize<TaliState>(original)!;
        backup.Config.Negocio = "Old business name";
        backup.Clientes[0].Notas = "Old notes";
        backup.Productos[0].DeletedAtUtc = null;
        backup.Productos[0].Activo = true;
        backup.Pedidos.Add(new Pedido
        {
            Id = 1, ClienteId = 1, Total = 100, Anticipo = 20, SaldoPendiente = 80,
            Items = [new() { ProductoId = 1, Cantidad = 1, PrecioUnitario = 100, CostoUnitario = 30 }]
        });
        backup.Movimientos.Add(new MovimientoFinanciero { Id = 1, PedidoId = 1, Monto = 20 });
        async Task Reject(string json, string name)
        {
            var before = JsonSerializer.Serialize(store.Data);
            try
            {
                using var input = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
                var parsed = await store.ReadBackupAsync(input);
                await store.RestoreMissingBackupAsync(parsed);
                check(false, name);
            }
            catch (InvalidDataException) { check(JsonSerializer.Serialize(store.Data) == before, name); }
        }
        await Reject("{}", "restore rejects unrelated JSON without changing live data");
        await Reject("{", "restore rejects malformed JSON without changing live data");
        var other = JsonNode.Parse(JsonSerializer.Serialize(backup))!;
        other["Config"]!["NegocioSyncId"] = Guid.NewGuid().ToString();
        await Reject(other.ToJsonString(), "restore rejects another business");
        var broken = JsonNode.Parse(JsonSerializer.Serialize(backup))!;
        broken["Pedidos"]![0]!["ClienteId"] = 999;
        await Reject(broken.ToJsonString(), "restore rejects orphaned references");
        broken = JsonNode.Parse(JsonSerializer.Serialize(backup))!;
        broken["Clientes"]!.AsArray().Add(broken["Clientes"]![0]!.DeepClone());
        await Reject(broken.ToJsonString(), "restore rejects duplicate identities");
        broken = JsonNode.Parse(JsonSerializer.Serialize(backup))!;
        broken["Clientes"]![0]!.AsObject().Remove("SyncId");
        await Reject(broken.ToJsonString(), "restore rejects omitted identities instead of generating new records");
        broken = JsonNode.Parse(JsonSerializer.Serialize(backup))!;
        broken["Clientes"]![0]!["SyncId"] = Guid.NewGuid().ToString();
        await Reject(broken.ToJsonString(), "restore rejects local ID collisions before writes");
        broken = JsonNode.Parse(JsonSerializer.Serialize(backup))!;
        broken["Movimientos"]![0]!["Monto"] = -1;
        await Reject(broken.ToJsonString(), "restore rejects negative financial amounts");
        broken = JsonNode.Parse(JsonSerializer.Serialize(backup))!;
        broken["Pedidos"]![0]!["Items"] = null;
        await Reject(broken.ToJsonString(), "restore rejects null sale details");
        await Reject(new string(' ', 10 * 1024 * 1024 + 1), "restore bounds input size before parsing");
        var result = await store.RestoreMissingBackupAsync(backup);
        check(result.Restored == 2 && await File.ReadAllTextAsync(result.RecoveryPath) == JsonSerializer.Serialize(JsonSerializer.Deserialize<TaliState>(original), new JsonSerializerOptions { WriteIndented = true }),
            "restore saves exact pre-operation snapshot in private recovery history");
        check(store.Data.Clientes[0].Notas == "Current edit" && store.Data.Productos[0].DeletedAtUtc.HasValue
            && !store.Data.Productos[0].Activo && store.Data.Config.Negocio != "Old business name",
            "restore retains current edits tombstones and connection configuration");
        var again = await store.RestoreMissingBackupAsync(backup);
        check(again.Restored == 0 && again.RecoveryPath == "", "restore replay is idempotent");
        var reloaded = new TaliStore();
        await reloaded.LoadAsync();
        check(reloaded.Data.Pedidos.Single().Items.Single().CostoUnitario == 30 && reloaded.OutstandingBalance == 80
            && reloaded.GetFinancialTotals().Income == 20 && reloaded.Data.Clientes[0].Notas == "Current edit",
            "restore survives real SQLite reload with linked items cash and balances");
        backup.Movimientos.Add(new MovimientoFinanciero { Id = 2, PedidoId = 1, Monto = 5 });
        await Reject(JsonSerializer.Serialize(backup), "restore refuses missing payments that could change an existing order balance");
        backup.Movimientos.RemoveAt(1);

#if !DOMAIN_ONLY
        var db = new SQLite.SQLiteConnection(Path.Combine(FileSystem.AppDataDirectory, "tali.db3"));
        db.Execute("CREATE TRIGGER reject_restore BEFORE INSERT ON productos BEGIN SELECT RAISE(ABORT, 'synthetic failure'); END;");
        backup.Productos.Add(new Producto { Id = 2, Nombre = "Missing product" });
        var beforeFailure = JsonSerializer.Serialize(store.Data);
        try { await store.RestoreMissingBackupAsync(backup); check(false, "restore rolls back SQLite failure"); }
        catch (SQLite.SQLiteException)
        {
            check(JsonSerializer.Serialize(store.Data) == beforeFailure, "restore resets live state after SQLite failure");
            var afterFailure = new TaliStore(); await afterFailure.LoadAsync();
            check(afterFailure.Data.Productos.Count == 1 && afterFailure.Data.Pedidos.Count == 1
                && afterFailure.GetFinancialTotals().Income == 20, "restore transaction failure preserves persisted rows");
        }
        db.Execute("DROP TRIGGER reject_restore;");
        db.Close();
        // The existing recovery directory is replaced only inside this isolated test directory.
        foreach (var path in Directory.GetFiles(Path.Combine(FileSystem.AppDataDirectory, "restore-history"))) File.Delete(path);
        Directory.Delete(Path.Combine(FileSystem.AppDataDirectory, "restore-history"));
        await File.WriteAllTextAsync(Path.Combine(FileSystem.AppDataDirectory, "restore-history"), "synthetic obstruction");
        try { await store.RestoreMissingBackupAsync(backup); check(false, "restore requires safety copy"); }
        catch (IOException) { check(JsonSerializer.Serialize(store.Data) == beforeFailure, "restore does not mutate data when safety copy cannot be saved"); }
#endif
    }
}
