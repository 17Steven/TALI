using System.Net;
using System.Text;
using System.Text.Json;
using Tali.Mobile.Models;
using Tali.Mobile.Services;

internal static class MigrationModeRegression
{
    internal static async Task RunAsync(Action<bool, string> check, string root)
    {
        FileSystem.AppDataDirectory = Path.Combine(root, "migration-mode");
        var store = new TaliStore(); await store.LoadAsync();
        check(store.CloudSyncPaused && !store.LocalDataReviewed, "migration fresh installation starts paused without review");
        var auth = new CountingAuth(); var server = new ReviewHttp();
        var sync = new TaliSupabaseSyncService(new HttpClient(server), auth);
        check(!(await sync.SyncAsync(store)).Success && !(await sync.SyncSolicitudesAsync(store)).Success
            && !(await sync.UploadPackagedBackupMovementsAsync(store)).Success && auth.Calls == 0 && server.Calls == 0,
            "migration pause blocks automatic manual and recovery sync before auth or HTTP");
        try { await store.EnableCloudSyncAsync(); check(false, "unreviewed activation denied"); }
        catch (InvalidOperationException) { check(store.CloudSyncPaused, "migration cannot enable before local review"); }
        check(!(await sync.ReviewCloudAsync(store)).CanEnable && auth.Calls == 0, "migration cloud review requires local review first");
        await store.ConfirmLocalDataReviewAsync();
        var reloaded = new TaliStore(); await reloaded.LoadAsync();
        check(reloaded.CloudSyncPaused && reloaded.LocalDataReviewed, "migration pause and local review survive SQLite reload");
        var before = JsonSerializer.Serialize(store.Data);
        var review = await sync.ReviewCloudAsync(store);
        check(review.CanEnable && server.Methods.All(x => x == HttpMethod.Get) && server.Calls == 13,
            "migration cloud review reads business and all twelve tables using GET only");
        check(store.CloudSyncPaused && JsonSerializer.Serialize(store.Data) == before,
            "migration successful cloud review neither activates nor mutates local business data");
        await store.EnableCloudSyncAsync();
        reloaded = new TaliStore(); await reloaded.LoadAsync();
        check(!reloaded.CloudSyncPaused && reloaded.LocalDataReviewed, "migration explicit activation persists across reload");
        var beforePauseCalls = server.Calls;
        var pausingAuth = new CountingAuth { AfterToken = store.PauseCloudSyncAsync };
        var interruptedBlocked = false;
        try { interruptedBlocked = !(await new TaliSupabaseSyncService(new HttpClient(server), pausingAuth).SyncAsync(store)).Success; }
        catch (InvalidOperationException) { interruptedBlocked = true; }
        check(interruptedBlocked && server.Calls == beforePauseCalls && store.CloudSyncPaused,
            "migration pause during token acquisition blocks even a queued HTTP operation");
        await store.PauseCloudSyncAsync();
        reloaded = new TaliStore(); await reloaded.LoadAsync();
        check(reloaded.CloudSyncPaused && !reloaded.LocalDataReviewed, "migration pausing invalidates prior local review");
        await File.WriteAllTextAsync(Path.Combine(FileSystem.AppDataDirectory, "sync-mode.json"), "{\"Paused\":false}");
        reloaded = new TaliStore(); await reloaded.LoadAsync();
        check(reloaded.CloudSyncPaused && !reloaded.LocalDataReviewed, "migration incomplete consent file fails closed");
        await File.WriteAllTextAsync(Path.Combine(FileSystem.AppDataDirectory, "sync-mode.json"), "broken");
        reloaded = new TaliStore(); await reloaded.LoadAsync();
        check(reloaded.CloudSyncPaused, "migration corrupt consent file fails closed");
        await store.ConfirmLocalDataReviewAsync();
        store.Data.Clientes.Add(new() { Id = 1, Nombre = "Synthetic local customer" });
        await store.SaveAsync();
        check(!store.LocalDataReviewed && store.CloudSyncPaused, "migration editing saved data invalidates review");
        await store.ConfirmLocalDataReviewAsync();
        server.NameMismatch = true;
        check(!(await sync.ReviewCloudAsync(store)).CanEnable && store.CloudSyncPaused, "migration refuses mismatched business settings");
        server.NameMismatch = false; server.FailTable = "productos";
        check(!(await sync.ReviewCloudAsync(store)).CanEnable && server.Methods.All(x => x == HttpMethod.Get),
            "migration incomplete schema or permissions cannot authorize activation");
        server.FailTable = null;
        var product = new Producto { Id = 1, Nombre = "Synthetic", UpdatedAtUtc = DateTime.UtcNow,
            LastSyncedAtUtc = DateTime.UtcNow.AddDays(-2) };
        store.Data.Productos.Add(product); await store.SaveAsync(); await store.ConfirmLocalDataReviewAsync();
        server.ProductRows = JsonSerializer.Serialize(new[] { new { id = product.SyncId, local_id = 1,
            updated_at = DateTime.UtcNow.AddDays(-1), deleted_at = (string?)null } });
        review = await sync.ReviewCloudAsync(store);
        check(!review.CanEnable && review.Conflicts == 1 && store.CloudSyncPaused, "migration blocks concurrent local and cloud edits");
        server.ProductRows = JsonSerializer.Serialize(new[] { new { id = Guid.NewGuid().ToString(), local_id = 1,
            updated_at = DateTime.UtcNow, deleted_at = (string?)null } });
        review = await sync.ReviewCloudAsync(store);
        check(!review.CanEnable && review.Conflicts == 1, "migration blocks conflicting local IDs with different identities");
        server.ProductRows = JsonSerializer.Serialize(new[] { new { id = Guid.NewGuid().ToString(), local_id = (int?)null,
            updated_at = DateTime.UtcNow, deleted_at = (string?)null } });
        check((await sync.ReviewCloudAsync(store)).CanEnable, "migration permits new remote records without local IDs without mutating them");
        var accountIdentity = Guid.NewGuid().ToString();
        object Movement(string type, decimal amount, string state, bool deleted, string? account) => new
        { id = Guid.NewGuid().ToString(), local_id = (int?)null, updated_at = DateTime.UtcNow,
            deleted_at = deleted ? DateTime.UtcNow.ToString("O") : null, tipo = type, monto = amount, estado = state, cuenta_por_pagar_id = account };
        server.ExtraRows["movimientos_financieros"] = JsonSerializer.Serialize(new[]
        { Movement("Ingreso", 100, "Activo", false, null), Movement("Ingreso", 999, "Cancelado", false, null),
            Movement("Egreso", 20, "Activo", false, accountIdentity), Movement("Egreso", 3, "Activo", false, null), Movement("Egreso", 999, "Activo", true, null) });
        server.ExtraRows["pedidos"] = JsonSerializer.Serialize(new[]
        {
            new { id = Guid.NewGuid().ToString(), local_id = (int?)null, updated_at = DateTime.UtcNow, deleted_at = (string?)null, estado = "Confirmado", saldo_pendiente = 40 },
            new { id = Guid.NewGuid().ToString(), local_id = (int?)null, updated_at = DateTime.UtcNow, deleted_at = (string?)null, estado = "Cancelado", saldo_pendiente = 999 }
        });
        server.ExtraRows["cuentas_por_pagar"] = JsonSerializer.Serialize(new[]
        {
            new { id = accountIdentity, local_id = (int?)null, updated_at = DateTime.UtcNow, deleted_at = (string?)null, estado = "Activa", total = 80 },
            new { id = Guid.NewGuid().ToString(), local_id = (int?)null, updated_at = DateTime.UtcNow, deleted_at = (string?)null, estado = "Cancelada", total = 999 }
        });
        review = await sync.ReviewCloudAsync(store);
        check(review.CanEnable && review.Income == 100 && review.Expenses == 23 && review.Receivable == 40 && review.Payable == 60,
            "migration read-only financial comparison excludes canceled deleted and closed records and deducts linked payments");
        server.ExtraRows.Clear();
        server.ProductRows = "[]"; server.Paginate = true;
        var callsBefore = server.Calls;
        review = await sync.ReviewCloudAsync(store);
        check(review.CanEnable && review.RemoteRecords == 1001 && server.Calls - callsBefore == 14,
            "migration cloud review reads all pages beyond the REST limit");
        server.Paginate = false;
        var backup = await store.CreateBackupAsync();
        var backupJson = await File.ReadAllTextAsync(backup);
        check(!backupJson.Contains("CloudSyncPaused") && !backupJson.Contains("LocalDataReviewed"),
            "migration consent is excluded from exported business JSON");
        await store.ConfirmLocalDataReviewAsync(); await store.EnableCloudSyncAsync();
        var imported = JsonSerializer.Deserialize<TaliState>(backupJson)!;
        await store.RestoreMissingBackupAsync(imported);
        reloaded = new TaliStore(); await reloaded.LoadAsync();
        check(reloaded.CloudSyncPaused && !reloaded.LocalDataReviewed,
            "migration even a duplicate restore pauses sync and requires fresh review");
        await store.ConfirmLocalDataReviewAsync();
        Directory.CreateDirectory(Path.Combine(FileSystem.AppDataDirectory, "sync-mode.json.new"));
        try { await store.EnableCloudSyncAsync(); check(false, "failed consent write cannot activate"); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { check(store.CloudSyncPaused, "migration consent storage failure cannot enable network writes"); }
    }

    private sealed class CountingAuth : ISupabaseAuthSessionService
    {
        public int Calls;
        public Func<Task>? AfterToken;
        public async Task<string> GetValidAccessTokenAsync(TaliConfig config, CancellationToken cancellationToken = default)
        { Calls++; if (AfterToken is not null) await AfterToken(); return "synthetic-review-token"; }
    }

    private sealed class ReviewHttp : HttpMessageHandler
    {
        public int Calls;
        public List<HttpMethod> Methods = [];
        public bool NameMismatch, Paginate;
        public string? FailTable;
        public string ProductRows = "[]";
        public Dictionary<string, string> ExtraRows = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++; Methods.Add(request.Method);
            if (request.Method != HttpMethod.Get) throw new Exception("Review attempted a write");
            var table = request.RequestUri!.AbsolutePath.Split('/').Last();
            var body = "[]";
            if (table == "negocios") body = JsonSerializer.Serialize(new[] { new { id = TaliConfig.DefaultNegocioSyncId,
                nombre = NameMismatch ? "Other" : "TALI", duena = "Tali", moneda = "COP" } });
            if (table == "productos")
            {
                body = ProductRows;
                if (Paginate)
                {
                    var count = request.RequestUri.Query.Contains("offset=1000") ? 1 : 1000;
                    body = JsonSerializer.Serialize(Enumerable.Range(0, count).Select(_ => new { id = Guid.NewGuid().ToString(),
                        local_id = (int?)null, updated_at = DateTime.UtcNow, deleted_at = (string?)null }));
                }
            }
            if (ExtraRows.TryGetValue(table, out var extra)) body = extra;
            return Task.FromResult(new HttpResponseMessage(table == FailTable ? HttpStatusCode.Forbidden : HttpStatusCode.OK)
            { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
