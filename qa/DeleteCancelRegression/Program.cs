using System.Net;
using System.Text.Json;
using Tali.Mobile.Models;
using Tali.Mobile.Services;

#if !DOMAIN_ONLY
SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());
#else
Console.WriteLine("Storage mode: TEST-ONLY IN-MEMORY DOUBLE. Native SQLite persistence/migration is NOT verified.");
#endif
var testRoot = Path.Combine(Path.GetTempPath(), "tali-delete-cancel-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(testRoot);
FileSystem.AppDataDirectory = testRoot;
FileSystem.PackageDirectory = testRoot;
var checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("FAIL: " + name);
    Console.WriteLine("PASS: " + name);
    checks++;
}

if (args.Contains("--finance-live"))
{
    await FinanceLiveRegression.RunAsync(Check, testRoot);
    Console.WriteLine($"PASS: {checks} finance live checks."); return;
}
if (args.Contains("--finance-upgrade"))
{
    await FinanceUpgradeRegression.RunAsync(Check);
    Console.WriteLine($"PASS: {checks} finance upgrade checks.");
    return;
}
if (args.Contains("--automatic-sync"))
{
    await AutomaticSyncRegression.RunAsync(Check, testRoot);
    Console.WriteLine($"PASS: {checks} automatic sync checks.");
    return;
}
if (args.Contains("--financial-reports"))
{
    FinancialReportRegression.Run(Check);
    Console.WriteLine($"PASS: {checks} financial report checks.");
    return;
}

if (args.Contains("--supabase-native-db"))
{
#if DOMAIN_ONLY
    throw new InvalidOperationException("Native verification requires real SQLite.");
#else
    await SupabaseSandboxRegression.CheckNativeAsync(Check, testRoot, args[Array.IndexOf(args, "--supabase-native-db") + 1]);
    return;
#endif
}

if (args.Contains("--supabase-sandbox"))
{
#if DOMAIN_ONLY
    throw new InvalidOperationException("Sandbox verification requires real SQLite.");
#else
    await SupabaseSandboxRegression.RunAsync(Check, testRoot);
    return;
#endif
}

if (args.Contains("--legacy-preservation"))
{
    await LegacyStatePreservationRegression.RunAsync(Check, testRoot);
    return;
}

if (args.Contains("--pre-migration"))
{
#if DOMAIN_ONLY
    throw new InvalidOperationException("Pre-migration validation requires real SQLite; use -p:DomainOnly=false.");
#else
    var backupArgument = Array.IndexOf(args, "--backup");
    var migrationBackupPath = backupArgument >= 0 ? args.ElementAtOrDefault(backupArgument + 1) : null;
    if (backupArgument >= 0 && string.IsNullOrWhiteSpace(migrationBackupPath)) throw new ArgumentException("A backup path is required.");
    var exportArgument = Array.IndexOf(args, "--native-export");
    if (exportArgument >= 0)
    {
        var exportedPath = args.ElementAtOrDefault(exportArgument + 1);
        if (string.IsNullOrWhiteSpace(migrationBackupPath) || string.IsNullOrWhiteSpace(exportedPath))
            throw new ArgumentException("Native export comparison requires --backup and --native-export.");
        PreMigrationRegression.CompareNativeExport(Check, migrationBackupPath, exportedPath);
        Console.WriteLine($"PASS: {checks} complete native Release export comparisons; no original files changed.");
        return;
    }
    var nativeArgument = Array.IndexOf(args, "--native-db");
    var nativeDatabasePath = nativeArgument >= 0 ? args.ElementAtOrDefault(nativeArgument + 1) : null;
    if (nativeArgument >= 0 && (string.IsNullOrWhiteSpace(nativeDatabasePath) || string.IsNullOrWhiteSpace(migrationBackupPath)))
        throw new ArgumentException("Native comparison requires both --native-db and --backup paths.");
    await PreMigrationRegression.RunAsync(Check, testRoot, migrationBackupPath, nativeDatabasePath);
    Console.WriteLine($"PASS: {checks} pre-migration checks using isolated temporary SQLite.");
    return;
#endif
}

var store = new TaliStore();
await store.LoadAsync();
var product = new Producto { Id = 1, Nombre = "Historical product", Activo = true };
store.Data.Productos.Add(product);
var quote = new Presupuesto { Id = 1, Items = [new() { ProductoId = 1 }] };
store.Data.Presupuestos.Add(quote);
Check(store.DeleteProduct(product) is null && product.DeletedAtUtc.HasValue && !product.Activo, "product soft delete retains historical reference");
Check(quote.Items[0].ProductoId == product.Id && store.Data.Productos.Contains(product), "product referenced by quote remains available for historical lookup");
Check(store.NextId(store.Data.Productos, x => x.Id) == 2, "tombstone identifiers are not reused");

var paid = new Pedido { Id = 1, PresupuestoId = 1, Total = 100, Anticipo = 40, SaldoPendiente = 60 };
store.Data.Pedidos.Add(paid);
store.AddMovimiento("Ingreso", "Anticipo", 40, paid.Id, "Deposit");
var receipt = store.Data.Movimientos.Last();
Check(store.RemoveOrder(paid, false) is not null && !paid.DeletedAtUtc.HasValue, "paid order cannot be deleted");
Check(store.RemoveQuote(quote, true) is not null && store.RemoveQuote(quote, false) is not null, "linked quotation cannot be canceled or deleted");
Check(store.RemoveOrder(paid, true) is null && paid.Estado == "Cancelado" && paid.SaldoPendiente == 0, "order cancellation clears receivable");
Check(store.GetFinancialTotals().Income == 40 && receipt.Estado == "Activo" && !receipt.DeletedAtUtc.HasValue, "order cancellation preserves real received money");
Check(store.OutstandingBalance == 0, "cancelled orders excluded from outstanding balance");
Check(store.RemoveMovement(receipt, false) is not null, "linked receipt cannot be deleted");
Check(store.RemoveMovement(receipt, true) is null && store.GetFinancialTotals().Income == 0 && paid.SaldoPendiente == 0, "receipt cancellation excludes income without reopening cancelled order");
Check(store.RemoveMovement(receipt, true) is not null, "repeated receipt cancellation has no second effect");

var open = new Pedido { Id = 2, Total = 100, Anticipo = 40, SaldoPendiente = 60 };
store.Data.Pedidos.Add(open);
store.AddMovimiento("Ingreso", "Anticipo", 40, open.Id, "Deposit");
var openDeposit = store.Data.Movimientos.Last();
Check(store.RemoveMovement(openDeposit, true) is null && open.SaldoPendiente == 100 && open.Anticipo == 0, "cancelling deposit restores linked order balance");
var overpaid = new Pedido { Id = 3, Total = 100, Anticipo = 150, SaldoPendiente = 0 };
store.Data.Pedidos.Add(overpaid);
store.AddMovimiento("Ingreso", "Anticipo", 150, overpaid.Id, "Overpayment");
store.AddMovimiento("Ingreso", "Venta", 30, overpaid.Id, "Additional payment");
Check(store.RemoveMovement(store.Data.Movimientos.Last(), true) is null && overpaid.SaldoPendiente == 0, "cancelling excess payment does not invent debt");

store.AddMovimiento("Egreso", "Insumos", 10, null, "Expense");
var expense = store.Data.Movimientos.Last();
Check(store.RemoveMovement(expense, false) is null && store.GetFinancialTotals().Expenses == 0, "deleting standalone expense updates totals");
var freeQuote = new Presupuesto { Id = 2, Items = [new() { ProductoId = 1 }] };
store.Data.Presupuestos.Add(freeQuote);
Check(store.RemoveQuote(freeQuote, true) is null && freeQuote.Estado == "Cancelado", "quotation cancellation preserves history");
Check(store.RemoveQuote(freeQuote, false) is null && freeQuote.DeletedAtUtc.HasValue && freeQuote.Items.All(x => x.DeletedAtUtc.HasValue), "quotation deletion propagates item tombstones");
var freeOrder = new Pedido { Id = 4, Items = [new() { ProductoId = 1 }] };
store.Data.Pedidos.Add(freeOrder);
Check(store.RemoveOrder(freeOrder, false) is null && freeOrder.DeletedAtUtc.HasValue && freeOrder.Items.All(x => x.DeletedAtUtc.HasValue), "unpaid order deletion propagates item tombstones");
var webOrder = new Pedido { Id = 5 };
store.Data.Pedidos.Add(webOrder);
store.Data.Solicitudes.Add(new() { Id = 1, PedidoConvertidoId = webOrder.Id });
Check(store.RemoveOrder(webOrder, false) is not null, "web request order history cannot be deleted");
await store.SaveAsync();
var loaded = new TaliStore();
await loaded.LoadAsync();
Check(loaded.Data.Productos.Single().DeletedAtUtc.HasValue && loaded.Data.Movimientos.First().Estado == "Cancelado", "storage mapping reload retains deletion and cancellation");
var backupPath = await loaded.CreateBackupAsync();
using (var backupDoc = JsonDocument.Parse(await File.ReadAllTextAsync(backupPath)))
    Check(backupDoc.RootElement.GetProperty("Movimientos")[0].GetProperty("Estado").GetString() == "Cancelado", "backup includes cancellation state");

#if !DOMAIN_ONLY
// Exercise upgrade from a pre-update SQLite table, independently of fresh schema creation.
FileSystem.AppDataDirectory = Path.Combine(testRoot, "upgrade");
Directory.CreateDirectory(FileSystem.AppDataDirectory);
var db = new SQLite.SQLiteConnection(Path.Combine(FileSystem.AppDataDirectory, "tali.db3"));
db.Execute("create table movimientos (Id integer primary key, Tipo text, Categoria text, Monto decimal, Fecha bigint, PedidoId integer, Descripcion text, SyncId text, UpdatedAtUtc bigint, DeletedAtUtc bigint, LastSyncedAtUtc bigint)");
db.Execute("insert into movimientos (Id, Tipo, Categoria, Monto, Descripcion) values (1, 'Ingreso', 'Venta', 5, 'Legacy row')");
db.Execute("create table config (Id integer primary key)");
db.Execute("insert into config (Id) values (1)");
db.Close();
var upgraded = new TaliStore();
await upgraded.LoadAsync();
Check(upgraded.Data.Movimientos.Single().Estado == "Activo" && upgraded.Data.Movimientos.Single().Monto == 5,
    "existing SQLite migration preserves legacy movement and defaults its state");
Check(upgraded.Data.Movimientos.Single().CuentaPorPagarId is null && upgraded.Data.Proveedores.Count == 0 && upgraded.Data.CuentasPorPagar.Count == 0,
    "existing SQLite upgrade adds nullable AP link and empty AP tables without converting legacy cash");
await upgraded.SaveAsync();

#else
Console.WriteLine("SKIP: actual SQLite schema upgrade (native provider blocked; test-only double cannot prove it).");
#endif

// Fake HTTP only: no requests ever reach Supabase or any external host.
FileSystem.AppDataDirectory = Path.Combine(testRoot, "sync");
var syncStore = new TaliStore();
await syncStore.LoadAsync();
await syncStore.ConfirmLocalDataReviewAsync();
await syncStore.EnableCloudSyncAsync();
var remoteProduct = new Producto { Id = 1, Nombre = "Deleted", LastSyncedAtUtc = DateTime.UtcNow.AddDays(-2) };
syncStore.Data.Productos.Add(remoteProduct);
syncStore.DeleteProduct(remoteProduct);
syncStore.AddMovimiento("Ingreso", "Venta", 20, null, "Canceled locally");
var canceled = syncStore.Data.Movimientos.Single();
syncStore.RemoveMovement(canceled, true);
syncStore.AddMovimiento("Egreso", "Insumos", 2, null, "Compatible active");
var canceledQuote = new Presupuesto { Id = 50 };
syncStore.Data.Presupuestos.Add(canceledQuote);
syncStore.RemoveQuote(canceledQuote, true);
var canceledOrder = new Pedido { Id = 50, Total = 30, SaldoPendiente = 20 };
syncStore.Data.Pedidos.Add(canceledOrder);
syncStore.RemoveOrder(canceledOrder, true);
var handler = new FakeHttp(false, remoteProduct, canceled) { Quote = canceledQuote, Order = canceledOrder };
var cloud = new TaliSupabaseSyncService(new HttpClient(handler), new FakeAuth());
var partial = await cloud.SyncAsync(syncStore);
Check(!partial.Success && partial.Message.Contains("movement-cancellation.sql"), "legacy cloud reports pending cancellation prerequisite");
Check(canceledQuote.Estado == "Cancelado" && canceledOrder.Estado == "Cancelado" && canceledOrder.SaldoPendiente == 0,
    "remote active quotation/order cannot undo terminal local cancellation");
Check(canceled.Estado == "Cancelado" && !canceled.LastSyncedAtUtc.HasValue, "legacy remote cannot overwrite or acknowledge pending cancellation");
Check(remoteProduct.DeletedAtUtc.HasValue && !remoteProduct.Activo, "newer remote active product cannot resurrect local tombstone");
Check(remoteProduct.SyncId == handler.ProductCloudId, "tombstone adopts existing remote identity to avoid local-id uniqueness collision");
Check(handler.Posts.Any(x => x.Table == "productos" && x.Body.Contains("deleted_at")), "legacy cloud receives product deletion tombstone");
var legacyMovements = handler.Posts.Single(x => x.Table == "movimientos_financieros").Body;
Check(!legacyMovements.Contains("estado") && !legacyMovements.Contains(canceled.SyncId), "legacy cloud receives only compatible movements without new keys");
Check(syncStore.Data.Movimientos.Last().LastSyncedAtUtc.HasValue, "compatible movements remain syncable on old cloud schema");
handler.SupportsState = true;
var complete = await cloud.SyncAsync(syncStore);
Check(complete.Success && canceled.LastSyncedAtUtc.HasValue, "after additive cloud migration cancellation is acknowledged");
Check(handler.Posts.Last(x => x.Table == "movimientos_financieros").Body.Contains("\"estado\":\"Cancelado\""), "new cloud receives explicit cancellation state");

// Existing packaged backup must not revive a local deletion or mark cancellation uploaded.
var packaged = new TaliState
{
    Config = syncStore.Data.Config,
    Movimientos = Enumerable.Range(1, 13).Select(id => new MovimientoFinanciero
    {
        Id = id,
        SyncId = Guid.NewGuid().ToString("D"),
        Tipo = "Ingreso",
        Monto = 10
    }).ToList()
};
await File.WriteAllTextAsync(Path.Combine(testRoot, "backup-movements-20260923.json"), JsonSerializer.Serialize(packaged));
syncStore.Data.Movimientos.Clear();
var deletedBackup = packaged.Movimientos[0];
syncStore.Data.Movimientos.Add(deletedBackup);
deletedBackup.PedidoId = null;
syncStore.RemoveMovement(deletedBackup, true);
if (!deletedBackup.PedidoId.HasValue) syncStore.RemoveMovement(deletedBackup, false);
var previousSync = deletedBackup.LastSyncedAtUtc;
handler.BackupIdentities = packaged.Movimientos.Select(x => new { id = x.SyncId, local_id = x.Id, updated_at = x.UpdatedAtUtc, deleted_at = x.DeletedAtUtc }).ToArray();
var recovery = await cloud.UploadPackagedBackupMovementsAsync(syncStore);
Check(recovery.Success && deletedBackup.Estado == "Cancelado" && deletedBackup.LastSyncedAtUtc == previousSync, "packaged backup preserves local canceled/deleted state and pending upload");
await PayablesRegression.RunAsync(Check, testRoot);
await LegacyStatePreservationRegression.RunAsync(Check, testRoot);
FinancialReportRegression.Run(Check);
CustomerListsRegression.Run(Check);
await BackupRoundTripRegression.RunAsync(Check, testRoot);
await RestoreBackupRegression.RunAsync(Check, testRoot);
await MigrationModeRegression.RunAsync(Check, testRoot);
Console.WriteLine($"PASS: {checks} offline regression checks. Temporary test databases: {testRoot}");

sealed class FakeHttp(bool supportsState, Producto product, MovimientoFinanciero movement) : HttpMessageHandler
{
    public bool SupportsState { get; set; } = supportsState;
    public string ProductCloudId { get; } = Guid.NewGuid().ToString("D");
    public object[]? BackupIdentities { get; set; }
    public Presupuesto? Quote { get; set; }
    public Pedido? Order { get; set; }
    public List<(string Table, string Body)> Posts { get; } = [];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var table = request.RequestUri!.AbsolutePath.Split('/').Last();
        var query = request.RequestUri.Query;
        if (query.Contains("select=estado"))
            return Response(SupportsState ? "[]" : "{\"code\":\"42703\",\"message\":\"column movimientos_financieros.estado does not exist\"}", SupportsState ? HttpStatusCode.OK : HttpStatusCode.BadRequest);
        if (request.Method == HttpMethod.Post)
        {
            Posts.Add((table, await request.Content!.ReadAsStringAsync(cancellationToken)));
            return Response("[]");
        }
        if (table == "movimientos_financieros" && query.Contains("select=id") && BackupIdentities is not null)
            return Response(JsonSerializer.Serialize(BackupIdentities));
        if (table == "presupuestos" && Quote is not null)
            return Response(JsonSerializer.Serialize(new[] { new { id = Quote.SyncId, local_id = Quote.Id, estado = "Enviado", updated_at = DateTime.UtcNow.AddHours(1), deleted_at = (DateTime?)null } }));
        if (table == "pedidos" && Order is not null)
            return Response(JsonSerializer.Serialize(new[] { new { id = Order.SyncId, local_id = Order.Id, estado = "Confirmado", saldo_pendiente = 20, updated_at = DateTime.UtcNow.AddHours(1), deleted_at = (DateTime?)null } }));
        if (table == "productos")
            return Response(JsonSerializer.Serialize(new[] { new { id = ProductCloudId, local_id = product.Id, nombre = "Remote active", activo = true, updated_at = DateTime.UtcNow.AddHours(1), deleted_at = (DateTime?)null } }));
        if (table == "movimientos_financieros" && query.Contains("select=*"))
            return Response(JsonSerializer.Serialize(new[] { new { id = movement.SyncId, local_id = movement.Id, tipo = "Ingreso", monto = 20, estado = SupportsState ? "Cancelado" : null, updated_at = DateTime.UtcNow.AddHours(1), deleted_at = (DateTime?)null } }));
        return Response("[]");
    }
    private static HttpResponseMessage Response(string body, HttpStatusCode status = HttpStatusCode.OK)
        => new(status) { Content = new StringContent(body) };
}
