using System.Text.Json;
using System.Text.Json.Nodes;
using Tali.Mobile.Models;
using Tali.Mobile.Services;

internal static class PreMigrationRegression
{
    internal static void CompareNativeExport(Action<bool, string> check, string backupPath, string exportPath)
    {
        var expected = JsonNode.Parse(File.ReadAllText(backupPath))!.AsObject();
        var actual = JsonNode.Parse(File.ReadAllText(exportPath))!.AsObject();
        NormalizeDates(expected); NormalizeDates(actual);
        foreach (var collection in new[] { "Productos", "Clientes", "Presupuestos", "Pedidos", "Movimientos", "Solicitudes", "Usuarios", "Proveedores", "CuentasPorPagar" })
        {
            var first = expected[collection]!.AsArray().OrderBy(x => x!["Id"]!.GetValue<int>()).ToList();
            var second = actual[collection]!.AsArray().OrderBy(x => x!["Id"]!.GetValue<int>()).ToList();
            check(first.Count == second.Count && first.Zip(second).All(x => JsonNode.DeepEquals(x.First, x.Second)),
                "native Release export preserves every field and nested detail for " + collection);
        }
        check(expected["Config"]!["NegocioSyncId"]!.GetValue<string>() == actual["Config"]!["NegocioSyncId"]!.GetValue<string>(),
            "native Release export retains the original business identity");
        check(!actual.ContainsKey("CloudSyncPaused") && !actual["Config"]!.AsObject().ContainsKey("LocalDataReviewed"),
            "native Release export excludes device sync consent");
    }

    private static void NormalizeDates(JsonNode? node)
    {
        if (node is JsonArray array) { foreach (var child in array) NormalizeDates(child); return; }
        if (node is not JsonObject obj) return;
        foreach (var property in obj.ToList())
        {
            if (property.Value is JsonValue value && value.TryGetValue<string>(out var text)
                && (property.Key.EndsWith("AtUtc", StringComparison.Ordinal) || property.Key.StartsWith("Fecha", StringComparison.Ordinal))
                && DateTime.TryParse(text, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var time))
                obj[property.Key] = property.Key.EndsWith("AtUtc", StringComparison.Ordinal)
                    ? time.Ticks : DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture).DateTime.Ticks;
            else NormalizeDates(property.Value);
        }
    }

    internal static async Task RunAsync(Action<bool, string> check, string root, string? backupPath, string? nativeDatabasePath = null)
    {
        FileSystem.AppDataDirectory = Path.Combine(root, "migration-source");
        var source = new TaliStore(); await source.LoadAsync();
        source.Data.Config.Negocio = "Migration synthetic business";
        source.Data.Config.Duena = "Synthetic owner";
        source.Data.Clientes.Add(new() { Id = 1, Nombre = "Synthetic customer", Notas = "Preserve edits" });
        source.Data.Productos.AddRange([
            new() { Id = 1, Nombre = "Active synthetic product", CostoProduccion = 12.25m, PrecioSugerido = 30.50m },
            new() { Id = 2, Nombre = "Deleted synthetic product", Activo = false, DeletedAtUtc = DateTime.UtcNow }
        ]);
        source.Data.Presupuestos.Add(new() { Id = 1, ClienteId = 1, Total = 61, Estado = "Aceptado",
            Items = [new() { ProductoId = 1, Cantidad = 2, PrecioUnitario = 30.50m, Personalizacion = "Blue" }] });
        source.Data.Pedidos.Add(new() { Id = 1, ClienteId = 1, PresupuestoId = 1, Total = 61, Anticipo = 20, SaldoPendiente = 41,
            Items = [new() { ProductoId = 1, Cantidad = 2, PrecioUnitario = 30.50m, CostoUnitario = 12.25m, Personalizacion = "Blue" }] });
        source.AddMovimiento("Ingreso", "Anticipo", 20, 1, "Synthetic deposit");
        source.Data.Proveedores.Add(new() { Id = 1, Nombre = "Synthetic supplier" });
        source.Data.CuentasPorPagar.Add(new() { Id = 1, ProveedorId = 1, Total = 50, Concepto = "Synthetic obligation" });
        source.Data.Movimientos.Add(new() { Id = 2, Tipo = "Egreso", Monto = 10, CuentaPorPagarId = 1 });
        source.Data.Movimientos.Add(new() { Id = 3, Tipo = "Ingreso", Monto = 5, Estado = "Cancelado" });
        source.Data.Usuarios.Add(new() { Id = 1, Nombre = "Synthetic operator", Email = "qa@synthetic.invalid" });
        source.Data.Solicitudes.Add(new() { Id = 1, ClienteNombre = "Synthetic customer", Estado = "Convertida", PedidoConvertidoId = 1,
            Items = [new() { ProductoId = 1, Cantidad = 2, PrecioUnitario = 30.50m }] });
        var exported = await source.CreateBackupAsync();
        var expected = JsonSerializer.Deserialize<TaliState>(await File.ReadAllTextAsync(exported))!;
        await RestoreAndCompare(expected, exported, "synthetic", source.GetFinancialTotals(), source.OutstandingBalance);

        if (backupPath is not null)
        {
            // Read-only access to the supplied backup. All writes remain in isolated temporary stores.
            var json = await File.ReadAllTextAsync(backupPath);
            TaliState snapshot;
            try { snapshot = JsonSerializer.Deserialize<TaliState>(json)!; }
            catch (JsonException) { throw new InvalidDataException("The supplied backup is not compatible JSON; no original data was changed."); }
            if (snapshot?.Config is null) throw new InvalidDataException("The supplied backup has no business configuration.");
            var income = snapshot.Movimientos.Where(x => !x.DeletedAtUtc.HasValue && x.Estado != "Cancelado" && x.Tipo == "Ingreso").Sum(x => x.Monto);
            var expenses = snapshot.Movimientos.Where(x => !x.DeletedAtUtc.HasValue && x.Estado != "Cancelado" && x.Tipo == "Egreso").Sum(x => x.Monto);
            var receivable = snapshot.Pedidos.Where(x => !x.DeletedAtUtc.HasValue && x.Estado != "Cancelado").Sum(x => x.SaldoPendiente);
            await RestoreAndCompare(snapshot, backupPath, "supplied-backup", (income, expenses), receivable);
        }

        async Task RestoreAndCompare(TaliState expectedState, string path, string name, (decimal Income, decimal Expenses) totals, decimal receivable)
        {
            FileSystem.AppDataDirectory = Path.Combine(root, "migration-destination-" + name);
            var compareNative = nativeDatabasePath is not null && name == "supplied-backup";
            if (compareNative)
            {
                Directory.CreateDirectory(FileSystem.AppDataDirectory);
                var localCopy = Path.Combine(FileSystem.AppDataDirectory, "tali.db3");
                File.Copy(nativeDatabasePath!, localCopy);
                using var integrityDb = new SQLite.SQLiteConnection(localCopy, SQLite.SQLiteOpenFlags.ReadOnly);
                check(integrityDb.ExecuteScalar<string>("PRAGMA integrity_check") == "ok", "Android SQLite integrity check");
            }
            var target = new TaliStore(); await target.LoadAsync();
            check(Guid.TryParse(expectedState.Config.NegocioSyncId, out var backupBusiness)
                && Guid.TryParse(target.Data.Config.NegocioSyncId, out var installedBusiness) && backupBusiness == installedBusiness,
                name + ": backup belongs to the business configured in the new installation");
            var previousConfig = JsonSerializer.SerializeToNode(target.Data.Config);
            using var stream = File.OpenRead(path);
            var validated = await target.ReadBackupAsync(stream);
            if (!compareNative)
            {
                var result = await target.RestoreMissingBackupAsync(validated);
                check(result.Restored > 0, name + ": recovery on a fresh database restores records");
            }
            var loaded = new TaliStore(); await loaded.LoadAsync();
            var expectedJson = JsonSerializer.SerializeToNode(expectedState)!.AsObject();
            var actualJson = JsonSerializer.SerializeToNode(loaded.Data)!.AsObject();
            // SQLite stores DateTime ticks without the JSON timezone suffix. Compare UTC ticks,
            // not the spelling of an otherwise identical timestamp, including nested items.
            NormalizeDates(expectedJson); NormalizeDates(actualJson);
            NormalizeDates(previousConfig);
            foreach (var collection in new[] { "Productos", "Clientes", "Presupuestos", "Pedidos", "Movimientos", "Solicitudes", "Usuarios", "Proveedores", "CuentasPorPagar" })
            {
                var expectedRows = expectedJson[collection]!.AsArray().OrderBy(x => x!["Id"]!.GetValue<int>()).ToList();
                var actualRows = actualJson[collection]!.AsArray().OrderBy(x => x!["Id"]!.GetValue<int>()).ToList();
                check(expectedRows.Count == actualRows.Count && expectedRows.Zip(actualRows).All(pair => JsonNode.DeepEquals(pair.First, pair.Second)),
                    name + ": complete fields and nested details survive SQLite recovery for " + collection);
            }
            check(loaded.GetFinancialTotals() == totals && loaded.OutstandingBalance == receivable,
                name + ": cash totals and receivables are unchanged");
            check(JsonNode.DeepEquals(actualJson["Config"], previousConfig),
                name + ": recovery preserves destination configuration; business display settings require explicit review");
            check((await loaded.RestoreMissingBackupAsync(validated)).Restored == 0,
                name + ": replay of the same backup adds no duplicates");
            Console.WriteLine(name + ": sessions and biometrics are not carried by JSON and require sign-in on the new installation.");
        }
    }
}
