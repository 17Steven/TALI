using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tali.Mobile.Models;
using Tali.Mobile.Services;

internal static class PayablesRegression
{
    public static async Task RunAsync(Action<bool, string> check, string root)
    {
        var store = await NewStore(root, "payables-domain");
        var supplier = new Proveedor();
        check(store.SaveSupplier(supplier, "Supplier", "123", "", true) is null, "AP supplier creation");
        var account = NewAccount(store, supplier, 100);
        check(store.GetFinancialTotals().Expenses == 0 && store.PayableBalance(account) == 100 && store.PayableStatus(account) == "Pendiente", "AP liability creates debt but no cash expense");
        check(store.SavePayable(new(), supplier.Id, "", "Test", "Insumos", DateTime.Today, DateTime.Today, 0, "") is not null, "AP nonpositive obligation rejected");
        check(store.SavePayable(new(), supplier.Id, "", "Test", "Insumos", DateTime.Today, DateTime.Today.AddDays(-1), 1, "") is not null, "AP invalid due date rejected");
        check(store.RegisterPayablePayment(account, 0, DateTime.Today, "", Guid.NewGuid().ToString()) is not null && store.RegisterPayablePayment(account, 101, DateTime.Today, "", Guid.NewGuid().ToString()) is not null, "AP nonpositive and overbalance payments rejected");
        check(store.RegisterPayablePayment(new() { Id = account.Id }, 1, DateTime.Today, "", Guid.NewGuid().ToString()) is not null, "AP stale selection rejected");
        var operation = Guid.NewGuid().ToString();
        check(store.RegisterPayablePayment(account, 25, DateTime.Today.AddDays(-1), "First", operation) is null && store.PayableStatus(account) == "Parcial" && store.PayableBalance(account) == 75 && store.GetFinancialTotals().Expenses == 25, "AP partial payment is exactly one linked cash expense");
        check(store.RegisterPayablePayment(account, 25, DateTime.Today.AddDays(-1), "First", operation) is null && store.Data.Movimientos.Count == 1, "AP repeated operation is idempotent");
        check(store.RegisterPayablePayment(account, 25, DateTime.Today.AddDays(-1), "Different real installment", Guid.NewGuid().ToString()) is null && store.Data.Movimientos.Count == 2, "AP separate same-value installments allowed");
        check(store.SavePayable(account, supplier.Id, "", "Changed", "Insumos", account.Fecha, account.FechaVencimiento, 49, "") is not null, "AP total cannot fall below active paid total");
        check(store.SavePayable(account, supplier.Id, "", "Changed", "Insumos", DateTime.Today, account.FechaVencimiento, 100, "") is not null, "AP document cannot move after active payment");
        var otherSupplier = new Proveedor(); store.SaveSupplier(otherSupplier, "Other", "", "", true);
        check(store.SavePayable(account, otherSupplier.Id, "", "Changed", "Insumos", account.Fecha, account.FechaVencimiento, 100, "") is not null, "AP paid account cannot change supplier");
        check(store.RegisterPayablePayment(account, 50, DateTime.Today, "Final", Guid.NewGuid().ToString()) is null && store.PayableStatus(account) == "Pagada", "AP full payment settles balance");
        var finalPayment = store.Data.Movimientos.Last();
        check(store.RemoveMovement(finalPayment, true) is null && store.PayableBalance(account) == 50 && store.GetFinancialTotals().Expenses == 50, "AP void after full payment restores debt and cash exactly once");
        check(store.RemoveMovement(finalPayment, true) is not null && store.PayableBalance(account) == 50, "AP repeated payment void has no second effect");
        check(store.RemoveMovement(store.Data.Movimientos.First(), true) is null && store.PayableBalance(account) == 75, "AP void after partial payment restores remaining balance");
        check(store.RemoveMovement(store.Data.Movimientos[1], false) is not null && store.RemovePayable(account, false) is not null && store.DeleteSupplier(supplier) is not null, "AP linked history cannot be destructively deleted");
        check(store.RemovePayable(account, true) is null && store.PayableBalance(account) == 0 && store.GetFinancialTotals().Expenses == 25, "AP cancellation removes unpaid remainder but preserves real cash");
        check(store.RegisterPayablePayment(account, 1, DateTime.Today, "", Guid.NewGuid().ToString()) is not null && store.SavePayable(account, supplier.Id, "", "", "Insumos", account.Fecha, account.FechaVencimiento, 100, "") is not null, "AP canceled account cannot receive payment or edits");
        check(store.RemoveMovement(store.Data.Movimientos[1], true) is null && store.PayableBalance(account) == 0 && store.GetFinancialTotals().Expenses == 0, "AP void of canceled obligation preserves cancellation");
        var rounded = NewAccount(store, supplier, 10.005m);
        check(rounded.Total == 10.01m && store.RegisterPayablePayment(rounded, 2.005m, DateTime.Today, "", Guid.NewGuid().ToString()) is null && store.PayablePaid(rounded) == 2.01m, "AP decimal money rounds to cents consistently");
        var expired = new CuentaPorPagar(); store.SavePayable(expired, supplier.Id, "", "Overdue", "Insumos", DateTime.Today.AddDays(-10), DateTime.Today.AddDays(-1), 5, "");
        check(store.PayableStatus(expired) == "Vencida", "AP overdue status derives due date");
        var disposable = NewAccount(store, otherSupplier, 5);
        check(store.RemovePayable(disposable, false) is null && disposable.DeletedAtUtc.HasValue && store.RegisterPayablePayment(disposable, 1, DateTime.Today, "", Guid.NewGuid().ToString()) is not null, "AP unused obligation tombstone cannot be paid");
        var unusedSupplier = new Proveedor(); store.SaveSupplier(unusedSupplier, "Unused", "", "", true);
        check(store.DeleteSupplier(unusedSupplier) is null && unusedSupplier.DeletedAtUtc.HasValue, "AP unused supplier soft-deletes");
        var concurrent = NewAccount(store, supplier, 10);
        var attempts = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() => store.RegisterPayablePayment(concurrent, 10, DateTime.Today, "Concurrent", Guid.NewGuid().ToString()))));
        check(attempts.Count(x => x is null) == 1 && store.PayablePaid(concurrent) == 10, "AP same-device concurrent mutation cannot overpay");
        await store.SaveAsync();
        var reloaded = new TaliStore(); await reloaded.LoadAsync();
        check(reloaded.Data.Proveedores.Count == 3 && reloaded.Data.CuentasPorPagar.Count == 5 && reloaded.Data.CuentasPorPagar.Single(x => x.SyncId == account.SyncId).Estado == "Cancelada" && reloaded.Data.Movimientos.Any(x => x.CuentaPorPagarId == account.Id && x.Estado == "Cancelado"), "AP storage reload preserves UUIDs links cancellation and tombstones");
        var backup = JsonNode.Parse(await File.ReadAllTextAsync(await reloaded.CreateBackupAsync()))!.AsObject();
        check(backup["Proveedores"]!.AsArray().Count == 3 && backup["CuentasPorPagar"]!.AsArray().Count == 5 && backup["Movimientos"]!.AsArray().Any(x => x!["CuentaPorPagarId"] is not null), "AP backup includes supplier obligation and payment links");

        FileSystem.AppDataDirectory = Path.Combine(root, "old-backup-upgrade"); Directory.CreateDirectory(FileSystem.AppDataDirectory);
        var legacy = JsonSerializer.SerializeToNode(new TaliState { Productos = [new() { Id = 1, Nombre = "Existing user product" }], Movimientos = [new() { Id = 1, Tipo = "Egreso", Monto = 7 }] })!.AsObject();
        legacy.Remove("Proveedores"); legacy.Remove("CuentasPorPagar"); legacy["Movimientos"]![0]!.AsObject().Remove("CuentaPorPagarId");
        await File.WriteAllTextAsync(Path.Combine(FileSystem.AppDataDirectory, "tali-data.json"), legacy.ToJsonString());
        var upgraded = new TaliStore(); await upgraded.LoadAsync();
        check(upgraded.Data.Proveedores.Count == 0 && upgraded.Data.CuentasPorPagar.Count == 0 && upgraded.Data.Movimientos.Single().Monto == 7 && upgraded.Data.Movimientos.Single().CuentaPorPagarId is null, "AP legacy JSON backup upgrades without inventing liabilities or relinking expenses");
        await SyncChecks(check, root);
    }

    private static async Task SyncChecks(Action<bool, string> check, string root)
    {
        var store = await NewStore(root, "ap-sync"); var supplier = new Proveedor(); store.SaveSupplier(supplier, "Local supplier", "", "", true);
        var account = NewAccount(store, supplier, 100); store.RegisterPayablePayment(account, 25, DateTime.Today, "Local payment", Guid.NewGuid().ToString());
        var payment = store.Data.Movimientos.Single(); store.AddMovimiento("Egreso", "Other", 3, null, "Ordinary");
        var ordinary = store.Data.Movimientos.Last();
        var server = new PayablesHttp { SupportsPayables = false, SupportsState = false };
        var cloud = new TaliSupabaseSyncService(new HttpClient(server), new FakeAuth());
        var legacy = await cloud.SyncAsync(store);
        check(!legacy.Success && legacy.Message.Contains("combined-payables-update.sql") && !payment.LastSyncedAtUtc.HasValue && !supplier.LastSyncedAtUtc.HasValue && !account.LastSyncedAtUtc.HasValue, "AP combined old schema retains all unsent AP records pending");
        check(ordinary.LastSyncedAtUtc.HasValue && server.Posts.Where(x => x.Table == "movimientos_financieros").All(x => !x.Body.Contains(payment.SyncId) && !x.Body.Contains("cuenta_por_pagar_id") && !x.Body.Contains("estado")), "AP old schema ordinary sync continues without leaking unlinked AP expenses");
        server.SupportsState = true; server.SupportsPayables = true;
        var result = await cloud.SyncAsync(store);
        check(result.Success && payment.LastSyncedAtUtc.HasValue && account.LastSyncedAtUtc.HasValue && supplier.LastSyncedAtUtc.HasValue, "AP migrated schema acknowledges only successfully sent records");
        var relevant = server.Posts.Where(x => x.Table is "proveedores" or "cuentas_por_pagar" || x.Body.Contains(payment.SyncId)).ToList();
        check(relevant.Select(x => x.Table).SequenceEqual(new[] { "proveedores", "cuentas_por_pagar", "movimientos_financieros" }), "AP upload order is supplier obligation payment");
        var accountRow = server.Row("cuentas_por_pagar", account.SyncId); var paymentRow = server.Row("movimientos_financieros", payment.SyncId);
        check(accountRow["proveedor_id"]!.GetValue<string>() == supplier.SyncId && paymentRow["cuenta_por_pagar_id"]!.GetValue<string>() == account.SyncId && accountRow["local_id"] is null && paymentRow["local_id"] is null, "AP sync uses UUID parent relations and no device-local uniqueness");
        var postCount = server.Posts.Count; await cloud.SyncAsync(store);
        check(server.Posts.Count == postCount && server.Count("movimientos_financieros") == 2, "AP repeated sync is idempotent with one remote receipt per UUID");
        store.RemoveMovement(payment, true); var canceledVersion = payment.UpdatedAtUtc;
        server.FailTable = "movimientos_financieros";
        var failure = await cloud.SyncAsync(store);
        check(!failure.Success && payment.Estado == "Cancelado" && payment.UpdatedAtUtc == canceledVersion && payment.LastSyncedAtUtc < payment.UpdatedAtUtc && store.PayableBalance(account) == 100, "AP failed void upload retains pending cancellation against active download");
        server.FailTable = null; await cloud.SyncAsync(store);
        check(server.Row("movimientos_financieros", payment.SyncId)["estado"]!.GetValue<string>() == "Cancelado" && payment.LastSyncedAtUtc >= payment.UpdatedAtUtc, "AP void round-trips after retry");

        var receiver = await NewStore(root, "ap-receiver");
        // Simulate another device using the same integer IDs for independent suppliers/accounts.
        var independent = new Proveedor(); receiver.SaveSupplier(independent, "Independent", "", "", true); NewAccount(receiver, independent, 6);
        var receiveResult = await new TaliSupabaseSyncService(new HttpClient(server), new FakeAuth()).SyncAsync(receiver);
        var imported = receiver.Data.CuentasPorPagar.Single(x => x.SyncId == account.SyncId);
        check(receiveResult.Success && receiver.Data.Proveedores.Select(x => x.SyncId).Distinct().Count() == 2 && imported.Id != 1 && receiver.Data.Movimientos.Single(x => x.SyncId == payment.SyncId).CuentaPorPagarId == imported.Id, "AP cross-device local ID collisions do not merge unrelated suppliers liabilities or payment links");

        var failedStore = await NewStore(root, "ap-parent-failure"); var failedSupplier = new Proveedor(); failedStore.SaveSupplier(failedSupplier, "Fails later", "", "", true);
        var failedAccount = NewAccount(failedStore, failedSupplier, 10); failedStore.RegisterPayablePayment(failedAccount, 5, DateTime.Today, "", Guid.NewGuid().ToString());
        var failedPayment = failedStore.Data.Movimientos.Single(); failedStore.AddMovimiento("Egreso", "Other", 2, null, "Still syncable");
        var failingServer = new PayablesHttp { FailTable = "cuentas_por_pagar" };
        var parentFailure = await new TaliSupabaseSyncService(new HttpClient(failingServer), new FakeAuth()).SyncAsync(failedStore);
        check(!parentFailure.Success && failedSupplier.LastSyncedAtUtc.HasValue && !failedAccount.LastSyncedAtUtc.HasValue && !failedPayment.LastSyncedAtUtc.HasValue && failedStore.Data.Movimientos.Last().LastSyncedAtUtc.HasValue, "AP parent partial failure retains account and payment pending but syncs ordinary expense");
        check(failingServer.Posts.Where(x => x.Table == "movimientos_financieros").All(x => !x.Body.Contains(failedPayment.SyncId)), "AP failed parent prevents payment upload as unlinked expense");

        var offlineClosed = await NewStore(root, "ap-offline-close"); var closedSupplier = new Proveedor(); offlineClosed.SaveSupplier(closedSupplier, "Offline cancellation", "", "", true);
        var closedAccount = NewAccount(offlineClosed, closedSupplier, 100); offlineClosed.RegisterPayablePayment(closedAccount, 30, DateTime.Today, "Real cash", Guid.NewGuid().ToString()); offlineClosed.RemovePayable(closedAccount, true);
        var closureServer = new PayablesHttp { FailTable = "movimientos_financieros" }; var closureCloud = new TaliSupabaseSyncService(new HttpClient(closureServer), new FakeAuth());
        var failedClosure = await closureCloud.SyncAsync(offlineClosed);
        check(!failedClosure.Success && !closedAccount.LastSyncedAtUtc.HasValue && closureServer.Row("cuentas_por_pagar", closedAccount.SyncId)["estado"]!.GetValue<string>() == "Activa" && closedAccount.Estado == "Cancelada", "AP staged offline cancellation is never acknowledged before real payment admission");
        closureServer.FailTable = null; var closedResult = await closureCloud.SyncAsync(offlineClosed);
        check(closedResult.Success && closedAccount.LastSyncedAtUtc.HasValue && closureServer.Row("cuentas_por_pagar", closedAccount.SyncId)["estado"]!.GetValue<string>() == "Cancelada" && closureServer.Row("movimientos_financieros", offlineClosed.Data.Movimientos.Single().SyncId)["estado"]!.GetValue<string>() == "Activo" && offlineClosed.GetFinancialTotals().Expenses == 30 && offlineClosed.PayableBalance(closedAccount) == 0, "AP offline create pay cancel sync preserves real expense then closes only unpaid remainder");

        var conflictStore = await NewStore(root, "ap-conflict"); var conflictSupplier = new Proveedor(); conflictStore.SaveSupplier(conflictSupplier, "Conflict", "", "", true);
        var conflictAccount = NewAccount(conflictStore, conflictSupplier, 100); var conflictServer = new PayablesHttp(); var conflictCloud = new TaliSupabaseSyncService(new HttpClient(conflictServer), new FakeAuth());
        await conflictCloud.SyncAsync(conflictStore); var intrinsicVersion = conflictAccount.UpdatedAtUtc;
        conflictStore.RegisterPayablePayment(conflictAccount, 80, DateTime.Today, "Already paid offline", Guid.NewGuid().ToString());
        var pending = conflictStore.Data.Movimientos.Single();
        conflictServer.Add("movimientos_financieros", PaymentJson(conflictAccount.SyncId, 60));
        var conflict = await conflictCloud.SyncAsync(conflictStore);
        check(!conflict.Success && conflict.Message.Contains("AP_PAYMENT_CONFLICT") && !pending.LastSyncedAtUtc.HasValue && conflictStore.PayableStatus(conflictAccount) == "Revisar sobrepago", "AP simulated cross-device rejection is actionable and retains real local payment pending for reconciliation");
        check(conflictAccount.UpdatedAtUtc == intrinsicVersion, "AP payment does not dirty stale intrinsic liability total");
        conflictStore.RemoveMovement(pending, true); var reconciled = await conflictCloud.SyncAsync(conflictStore);
        check(reconciled.Success && conflictStore.PayableBalance(conflictAccount) == 40 && pending.LastSyncedAtUtc >= pending.UpdatedAtUtc, "AP explicit erroneous-record void resolves simulated conflict without repeating real cash");

        var mutationStore = await NewStore(root, "ap-upload-version"); var changingSupplier = new Proveedor(); mutationStore.SaveSupplier(changingSupplier, "Before", "", "", true);
        var mutationServer = new PayablesHttp { AfterPost = table => { if (table == "proveedores") mutationStore.SaveSupplier(changingSupplier, "During upload", "", "", true); } };
        await new TaliSupabaseSyncService(new HttpClient(mutationServer), new FakeAuth()).SyncAsync(mutationStore);
        check(!changingSupplier.LastSyncedAtUtc.HasValue && changingSupplier.Nombre == "During upload", "AP edits made during HTTP upload are not falsely acknowledged");

        var pageStore = await NewStore(root, "ap-pagination"); var pageServer = new PayablesHttp();
        for (var i = 0; i < 1001; i++) pageServer.Add("proveedores", new JsonObject { ["id"] = Guid.NewGuid().ToString(), ["local_id"] = 1, ["nombre"] = $"Supplier {i}", ["activo"] = true, ["updated_at"] = DateTime.UtcNow.ToString("O") });
        await new TaliSupabaseSyncService(new HttpClient(pageServer), new FakeAuth()).SyncAsync(pageStore);
        check(pageStore.Data.Proveedores.Count == 1001 && pageServer.Gets.Any(x => x.Contains("proveedores") && x.Contains("offset=1000")), "AP downloads all rows beyond the 1000-row REST page");
        check(server.Posts.Concat(failingServer.Posts).Where(x => x.Table == "movimientos_financieros").All(x => UniformKeys(x.Body)), "AP PostgREST movement batches always have uniform property keys including nullable links");
        var sql = await File.ReadAllTextAsync(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../docs/db/combined-payables-update.sql")));
        check(sql.Contains("foreign key (negocio_id, proveedor_id)") && sql.Contains("foreign key (negocio_id, cuenta_por_pagar_id)") && sql.Contains("enable row level security") && sql.Contains("to authenticated") && !sql.Contains("security definer", StringComparison.OrdinalIgnoreCase), "AP migration structural check contains same-tenant FKs and authenticated RLS without privileged trigger execution");
        check(sql.Contains("for update") && sql.Contains("other_paid + new.monto > account.total") && sql.Contains("coalesce(new.cuenta_por_pagar_id, existing.cuenta_por_pagar_id)"), "AP migration structural check contains serialized aggregate admission and legacy-link preservation (not PostgreSQL runtime proof)");
        var paymentTrigger = sql[sql.IndexOf("create or replace function public.tali_guard_payable_payment", StringComparison.Ordinal)..].Replace("\r\n", "\n");
        var deletionGuard = paymentTrigger.IndexOf("if new.deleted_at is not null then", StringComparison.Ordinal);
        check(paymentTrigger.Contains("if new.cuenta_por_pagar_id is null then return new; end if;\n    -- Includes new linked inserts and legacy upserts after restoring their existing AP link.\n    if new.deleted_at is not null then") &&
            deletionGuard > paymentTrigger.IndexOf("coalesce(new.cuenta_por_pagar_id, existing.cuenta_por_pagar_id)", StringComparison.Ordinal) &&
            deletionGuard < paymentTrigger.IndexOf("next_active :=", StringComparison.Ordinal) && paymentTrigger.Contains("estado=Cancelado and deleted_at=null"),
            "AP migration structural check rejects linked payment soft-delete before active-state branching while retaining explicit void and legacy linkage (not SQL runtime proof)");
    }

    private static bool UniformKeys(string body)
    {
        var rows = JsonNode.Parse(body)!.AsArray();
        return rows.Count < 2 || rows.All(x => x!.AsObject().Select(p => p.Key).Order().SequenceEqual(rows[0]!.AsObject().Select(p => p.Key).Order()));
    }
    private static JsonObject PaymentJson(string accountId, decimal amount) => new()
    { ["id"] = Guid.NewGuid().ToString(), ["cuenta_por_pagar_id"] = accountId, ["tipo"] = "Egreso", ["monto"] = amount, ["estado"] = "Activo", ["fecha"] = DateTime.Today.ToString("yyyy-MM-dd"), ["updated_at"] = DateTime.UtcNow.ToString("O") };
    private static CuentaPorPagar NewAccount(TaliStore store, Proveedor supplier, decimal total)
    {
        var account = new CuentaPorPagar();
        var error = store.SavePayable(account, supplier.Id, "", "Supplier obligation", "Insumos", DateTime.Today.AddDays(-5), DateTime.Today.AddDays(10), total, "");
        if (error is not null) throw new InvalidOperationException(error); return account;
    }
    private static async Task<TaliStore> NewStore(string root, string suffix)
    {
        FileSystem.AppDataDirectory = Path.Combine(root, suffix); Directory.CreateDirectory(FileSystem.AppDataDirectory);
        var store = new TaliStore(); await store.LoadAsync();
        await store.ConfirmLocalDataReviewAsync(); await store.EnableCloudSyncAsync();
        return store;
    }
}

// Fake REST boundary only: it exercises application pending/merge behavior, NOT real PostgreSQL locking/RLS.
internal sealed class PayablesHttp : HttpMessageHandler
{
    public bool SupportsState { get; set; } = true;
    public bool SupportsPayables { get; set; } = true;
    public string? FailTable { get; set; }
    public Action<string>? AfterPost { get; set; }
    public List<(string Table, string Body)> Posts { get; } = [];
    public List<string> Gets { get; } = [];
    private readonly Dictionary<string, Dictionary<string, JsonObject>> _rows = [];
    public void Add(string table, JsonObject row) { if (!_rows.ContainsKey(table)) _rows[table] = []; _rows[table][row["id"]!.GetValue<string>()] = row; }
    public JsonObject Row(string table, string id) => _rows[table][id];
    public int Count(string table) => _rows.GetValueOrDefault(table)?.Count ?? 0;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var table = request.RequestUri!.AbsolutePath.Split('/').Last(); var query = request.RequestUri.Query;
        if (request.Method == HttpMethod.Get)
        {
            Gets.Add(request.RequestUri.ToString());
            if (query.Contains("select=estado")) return SupportsState ? Response("[]") : Error("42703", "missing estado");
            if ((table is "proveedores" or "cuentas_por_pagar" || query.Contains("select=cuenta_por_pagar_id")) && !SupportsPayables) return Error("PGRST205", "missing AP schema");
            if (query.Contains("limit=0")) return Response("[]");
            var rows = _rows.GetValueOrDefault(table)?.Values.AsEnumerable() ?? [];
            var offsetPart = query.TrimStart('?').Split('&').FirstOrDefault(x => x.StartsWith("offset="));
            var offset = offsetPart is null ? 0 : int.Parse(offsetPart.Split('=')[1]);
            return Response(JsonSerializer.Serialize(rows.Skip(offset).Take(1000)));
        }
        if (request.Method == HttpMethod.Post)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken); Posts.Add((table, body));
            if (table == FailTable) return Error("23514", "simulated partial failure");
            var batch = JsonNode.Parse(body)!.AsArray().Select(x => x!.AsObject()).ToList();
            if (table == "movimientos_financieros")
                foreach (var row in batch.Where(x => x["cuenta_por_pagar_id"] is not null && x["estado"]?.GetValue<string>() != "Cancelado"))
                {
                    var accountId = row["cuenta_por_pagar_id"]!.GetValue<string>(); var id = row["id"]!.GetValue<string>();
                    if (Row("cuentas_por_pagar", accountId)["estado"]!.GetValue<string>() == "Cancelada" && !_rows.GetValueOrDefault(table)!.ContainsKey(id)) return Error("23514", "AP_ACCOUNT_CLOSED");
                    var paid = (_rows.GetValueOrDefault(table)?.Values.AsEnumerable() ?? []).Where(x => x["id"]!.GetValue<string>() != id && x["cuenta_por_pagar_id"]?.GetValue<string>() == accountId && x["estado"]?.GetValue<string>() != "Cancelado").Sum(x => x["monto"]!.GetValue<decimal>());
                    if (paid + row["monto"]!.GetValue<decimal>() > Row("cuentas_por_pagar", accountId)["total"]!.GetValue<decimal>()) return Error("23514", "AP_PAYMENT_CONFLICT: another device already paid");
                }
            foreach (var row in batch.Where(x => x["id"] is not null)) Add(table, row.DeepClone().AsObject());
            AfterPost?.Invoke(table); return Response("[]");
        }
        return Response("[]");
    }
    private static HttpResponseMessage Error(string code, string message) => Response(JsonSerializer.Serialize(new { code, message }), HttpStatusCode.BadRequest);
    private static HttpResponseMessage Response(string body, HttpStatusCode status = HttpStatusCode.OK) => new(status) { Content = new StringContent(body) };
}
