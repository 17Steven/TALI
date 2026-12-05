using System.Text.Json;
using Tali.Mobile.Models;
using Tali.Mobile.Services;

internal static class LegacyStatePreservationRegression
{
    internal static async Task RunAsync(Action<bool, string> check, string root)
    {
        FileSystem.AppDataDirectory = Path.Combine(root, "legacy-shaped-sqlite");
        var sqlite = new TaliStore();
        await sqlite.LoadAsync();
        check(sqlite.Data.Productos.Count == 0 && sqlite.Data.Clientes.Count == 0 && sqlite.Data.Movimientos.Count == 0
            && sqlite.Data.Proveedores.Count == 0 && sqlite.Data.CuentasPorPagar.Count == 0,
            "new production store starts empty without sample records");
        var fixture = CreateLegacyShapedState();
        sqlite.Data.Productos.AddRange(fixture.Productos);
        sqlite.Data.Clientes.AddRange(fixture.Clientes);
        sqlite.Data.Presupuestos.AddRange(fixture.Presupuestos);
        sqlite.Data.Pedidos.AddRange(fixture.Pedidos);
        sqlite.Data.Movimientos.AddRange(fixture.Movimientos);
        sqlite.Data.Proveedores.AddRange(fixture.Proveedores);
        sqlite.Data.CuentasPorPagar.AddRange(fixture.CuentasPorPagar);
        sqlite.Data.Usuarios.AddRange(fixture.Usuarios);
        await sqlite.SaveAsync();
        var reloaded = new TaliStore();
        await reloaded.LoadAsync();
        CheckPreserved(reloaded.Data, check, "SQLite load");
        await reloaded.SaveAsync();
        var savedAgain = new TaliStore();
        await savedAgain.LoadAsync();
        CheckPreserved(savedAgain.Data, check, "SQLite save/reload");

        FileSystem.AppDataDirectory = Path.Combine(root, "legacy-shaped-json");
        Directory.CreateDirectory(FileSystem.AppDataDirectory);
        await File.WriteAllTextAsync(Path.Combine(FileSystem.AppDataDirectory, "tali-data.json"), JsonSerializer.Serialize(CreateLegacyShapedState()));
        var migrated = new TaliStore();
        await migrated.LoadAsync();
        CheckPreserved(migrated.Data, check, "legacy JSON migration");
        var migratedReload = new TaliStore();
        await migratedReload.LoadAsync();
        CheckPreserved(migratedReload.Data, check, "migrated SQLite reload");
    }

    private static void CheckPreserved(TaliState state, Action<bool, string> check, string stage)
    {
        check(state.Productos.Count == 3 && state.Clientes.Count == 2 && state.Presupuestos.Count == 1
            && state.Pedidos.Count == 2 && state.Movimientos.Count == 3, $"{stage} preserves legacy-shaped business history");
        check(state.Proveedores.Single().Nombre == "Existing supplier" && state.CuentasPorPagar.Single().Total == 55000
            && state.CuentasPorPagar.Single().ProveedorId == state.Proveedores.Single().Id,
            $"{stage} retains supplier and payable added after initial records");
        check(state.Clientes.Single(x => x.Id == 1).Notas == "Customer-edited notes" && state.Usuarios.Single().Nombre == "Existing user",
            $"{stage} retains customer edits and user data ignored by old demo heuristic");
    }

    // Exact old heuristic shape with additional legitimate state; all records are synthetic.
    private static TaliState CreateLegacyShapedState() => new()
    {
        Productos =
        [
            new() { Id = 1, Nombre = "Mochila Aurora", CostoProduccion = 85000, PrecioSugerido = 165000 },
            new() { Id = 2, Nombre = "Mini Sol", CostoProduccion = 52000, PrecioSugerido = 105000 },
            new() { Id = 3, Nombre = "Bolso Salvia", CostoProduccion = 115000, PrecioSugerido = 230000 }
        ],
        Clientes =
        [
            new() { Id = 1, Nombre = "María Gómez", Telefono = "573001112233", Notas = "Customer-edited notes" },
            new() { Id = 2, Nombre = "Laura Ríos", Telefono = "573114445566" }
        ],
        Presupuestos = [new() { Id = 1, Total = 230000, MargenEstimado = 115000 }],
        Pedidos =
        [
            new() { Id = 1, Total = 165000, Anticipo = 80000, SaldoPendiente = 85000 },
            new() { Id = 2, Total = 210000, Anticipo = 100000, SaldoPendiente = 0 }
        ],
        Movimientos =
        [
            new() { Id = 1, Tipo = "Ingreso", Monto = 80000 },
            new() { Id = 2, Tipo = "Ingreso", Monto = 210000 },
            new() { Id = 3, Tipo = "Egreso", Monto = 74000 }
        ],
        Proveedores = [new() { Id = 1, Nombre = "Existing supplier" }],
        CuentasPorPagar = [new() { Id = 1, ProveedorId = 1, Concepto = "Existing obligation", Total = 55000 }],
        Usuarios = [new() { Id = 1, Nombre = "Existing user" }]
    };
}
