using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Tali.Mobile.Models;
using Tali.Mobile.Services;

// Explicit opt-in integration test. Only the independently created sandbox host is permitted.
internal static class SupabaseSandboxRegression
{
    internal const string Host = "ovxmbocmwcogwodttgwk.supabase.co";
    internal const string Business = "e0667021-d0a5-483a-b4a5-385c26f0b527";

    public static async Task CheckNativeAsync(Action<bool, string> check, string root, string nativeDb)
    {
        File.Copy(nativeDb, Path.Combine(root, "tali.db3"));
        using (var db = new SQLite.SQLiteConnection(Path.Combine(root, "tali.db3"), SQLite.SQLiteOpenFlags.ReadOnly))
            check(db.ExecuteScalar<string>("PRAGMA integrity_check") == "ok", "captured Android sandbox SQLite has valid integrity");
        var store = new TaliStore();
        await store.LoadAsync();
        check(store.Data.Config.SupabaseUrl == "https://" + Host && store.Data.Config.NegocioSyncId == Business,
            "actual Android SQLite points exclusively to the independent test project");
        check(store.Data.Clientes.Count(x => x.Nombre == "PRUEBA_ANDROID_20261209") == 1,
            "native client form saved exactly one explicitly fictitious Android test record");
        using var location = JsonDocument.Parse(await File.ReadAllTextAsync("artifacts/supabase-test-20261209/private-location.json"));
        using var credentials = JsonDocument.Parse(await File.ReadAllTextAsync(location.RootElement.GetProperty("CredentialsPath").GetString()!));
        using var http = new HttpClient(new SandboxTransport()) { Timeout = TimeSpan.FromSeconds(45) };
        using var login = new HttpRequestMessage(HttpMethod.Post, "https://" + Host + "/auth/v1/token?grant_type=password");
        login.Headers.Add("apikey", store.Data.Config.SupabaseAnonKey);
        login.Content = JsonContent.Create(new { email = credentials.RootElement.GetProperty("AuthorizedUserEmail").GetString(), password = credentials.RootElement.GetProperty("AuthPassword").GetString() });
        using var response = await http.SendAsync(login);
        check(response.IsSuccessStatusCode, "native comparison authenticates only to sandbox");
        using var session = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = session.RootElement.GetProperty("access_token").GetString()!;
        var groups = new (string Table, IEnumerable<SyncTrackedModel> Rows)[]
        {
            ("productos",store.Data.Productos), ("clientes",store.Data.Clientes),
            ("presupuestos",store.Data.Presupuestos), ("presupuesto_items",store.Data.Presupuestos.SelectMany(x=>x.Items)),
            ("pedidos",store.Data.Pedidos), ("pedido_items",store.Data.Pedidos.SelectMany(x=>x.Items)),
            ("solicitudes_pedido",store.Data.Solicitudes), ("solicitud_pedido_items",store.Data.Solicitudes.SelectMany(x=>x.Items)),
            ("movimientos_financieros",store.Data.Movimientos), ("usuarios",store.Data.Usuarios),
            ("proveedores",store.Data.Proveedores), ("cuentas_por_pagar",store.Data.CuentasPorPagar)
        };
        foreach (var group in groups)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://" + Host + "/rest/v1/" + group.Table + "?negocio_id=eq." + Business + "&select=id");
            request.Headers.Add("apikey",store.Data.Config.SupabaseAnonKey);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer",token);
            using var rows = await http.SendAsync(request);
            check(rows.IsSuccessStatusCode, "can read sandbox " + group.Table);
            using var json = JsonDocument.Parse(await rows.Content.ReadAsStringAsync());
            var ids = json.RootElement.EnumerateArray().Select(x=>x.GetProperty("id").GetString()!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            check(ids.Count == group.Rows.Count() && ids.SetEquals(group.Rows.Select(x=>x.SyncId)), "native SQLite UUIDs match server for " + group.Table);
        }
        await store.ConfirmLocalDataReviewAsync();
        var review = await new TaliSupabaseSyncService(http,new SandboxAuth(token)).ReviewCloudAsync(store);
        var totals = store.GetFinancialTotals();
        check(review.CanEnable && review.Income == totals.Income && review.Expenses == totals.Expenses
            && review.Receivable == store.OutstandingBalance && review.Payable == store.PayablesOutstanding,
            "actual Android SQLite matches all four sandbox financial totals");
        Console.WriteLine("PASS: native Android snapshot verified against sandbox with read-only requests; original device files unchanged.");
    }

    public static async Task RunAsync(Action<bool, string> check, string root)
    {
        using var environment = JsonDocument.Parse(await File.ReadAllTextAsync("artifacts/supabase-test-20261209/environment.json"));
        var cfg = environment.RootElement;
        check(cfg.GetProperty("ProjectUrl").GetString() == "https://" + Host
            && cfg.GetProperty("BusinessId").GetString() == Business, "sandbox endpoint and business are pinned independently of production");
        var key = cfg.GetProperty("PublishableKey").GetString()!;
        check(key.StartsWith("sb_publishable_"), "integration client uses only a publishable key");
        using var location = JsonDocument.Parse(await File.ReadAllTextAsync("artifacts/supabase-test-20261209/private-location.json"));
        using var credentials = JsonDocument.Parse(await File.ReadAllTextAsync(location.RootElement.GetProperty("CredentialsPath").GetString()!));
        var secret = credentials.RootElement;
        using var transport = new SandboxTransport();
        using var http = new HttpClient(transport) { Timeout = TimeSpan.FromSeconds(45) };
        foreach (var blocked in new[] { TaliConfig.DefaultSupabaseUrl, "http://" + Host, "https://" + Host + ":444" })
        {
            var refused = false;
            try { using var response = await http.GetAsync(blocked + "/rest/v1/clientes"); }
            catch (InvalidOperationException) { refused = true; }
            check(refused && transport.Requests == 0, "transport rejects production or an unsafe origin before network access");
        }
        async Task<HttpResponseMessage> Send(HttpMethod method, string path, string? token = null, object? body = null)
        {
            using var request = new HttpRequestMessage(method, "https://" + Host + path);
            request.Headers.Add("apikey", key);
            if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is not null) request.Content = JsonContent.Create(body);
            return await http.SendAsync(request);
        }
        async Task<string> Login(string email)
        {
            using var response = await Send(HttpMethod.Post, "/auth/v1/token?grant_type=password", body: new
            { email, password = secret.GetProperty("AuthPassword").GetString() });
            check(response.IsSuccessStatusCode, "sandbox Auth accepts a confirmed fictitious account");
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return json.RootElement.GetProperty("access_token").GetString()!;
        }
        var token = await Login(secret.GetProperty("AuthorizedUserEmail").GetString()!);
        var outsider = await Login(secret.GetProperty("UnauthorizedUserEmail").GetString()!);
        using (var denied = await Send(HttpMethod.Get, "/rest/v1/clientes?select=id"))
            check(denied.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, "anon cannot read private clients");
        using (var denied = await Send(HttpMethod.Get, "/rest/v1/productos?select=costo_produccion"))
            check(denied.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, "anon cannot read production costs");
        using (var catalog = await Send(HttpMethod.Get, "/rest/v1/productos?select=id,nombre"))
            check(catalog.IsSuccessStatusCode, "anon can query only the public catalog columns");
        using (var denied = await Send(HttpMethod.Post, "/rest/v1/usuarios", outsider, new
        { id = Guid.NewGuid(), negocio_id = Business, nombre = "Unauthorized test", email = secret.GetProperty("UnauthorizedUserEmail").GetString() }))
            check(denied.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, "unprovisioned account cannot grant itself membership");
        using (var denied = await Send(HttpMethod.Post, "/rest/v1/clientes", outsider, new
        { id = Guid.NewGuid(), negocio_id = Business, nombre = "Unauthorized test" }))
            check(denied.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, "unprovisioned account cannot write private clients");

        var cloud = new TaliSupabaseSyncService(http, new SandboxAuth(token));
        async Task<TaliStore> NewStore(string name)
        {
            FileSystem.AppDataDirectory = Path.Combine(root, name);
            Directory.CreateDirectory(FileSystem.AppDataDirectory);
            var store = new TaliStore();
            await store.LoadAsync();
            store.ConfigureCloudSync("https://" + Host, key, Business);
            store.Data.Config.Negocio = "TALI PRUEBAS";
            store.Data.Config.Duena = "Pruebas";
            await store.SaveAsync();
            var before = transport.Requests;
            check(!(await cloud.SyncAsync(store)).Success && transport.Requests == before, name + " remains offline until explicit activation");
            await store.ConfirmLocalDataReviewAsync();
            var review = await cloud.ReviewCloudAsync(store);
            check(review.CanEnable, name + " passes read-only cloud review: " + review.Message);
            await store.EnableCloudSyncAsync();
            check(!store.CloudSyncPaused, name + " explicitly enables sandbox synchronization");
            return store;
        }
        async Task Sync(TaliStore store, string name)
        {
            FileSystem.AppDataDirectory = Path.Combine(root, name);
            var result = await cloud.SyncAsync(store);
            check(result.Success, name + " completes real Supabase sync: " + result.Message);
        }
        var sender = await NewStore("sender");
        await Sync(sender, "sender");
        var run = Guid.NewGuid().ToString("N")[..10];
        var product = new Producto { Id = 10001, Nombre = "PRUEBA producto " + run, CostoProduccion = 10, PrecioSugerido = 30, PrecioMayorista = 25 };
        var client = new Cliente { Id = 10001, Nombre = "PRUEBA cliente " + run, Notas = "Ficticio" };
        // Use fresh local IDs on reruns; no existing sandbox rows are removed.
        product.Id = sender.NextId(sender.Data.Productos, x => x.Id);
        client.Id = sender.NextId(sender.Data.Clientes, x => x.Id);
        sender.Data.Productos.Add(product);
        sender.Data.Clientes.Add(client);
        var quote = new Presupuesto { Id = sender.NextId(sender.Data.Presupuestos, x => x.Id), ClienteId = client.Id, Total = 30,
            Items = [new PresupuestoItem { ProductoId = product.Id, Cantidad = 1, PrecioUnitario = 30 }] };
        sender.Data.Presupuestos.Add(quote);
        var request = new SolicitudPedido { Id = sender.NextId(sender.Data.Solicitudes, x => x.Id), ClienteNombre = "PRUEBA web " + run,
            ProductoSolicitado = product.Nombre, Items = [new SolicitudPedidoItem { ProductoId = product.Id, Cantidad = 1, PrecioUnitario = 30 }] };
        sender.Data.Solicitudes.Add(request);
        var order = new Pedido { Id = sender.NextId(sender.Data.Pedidos, x => x.Id), ClienteId = client.Id, Total = 30, Anticipo = 10, SaldoPendiente = 20,
            Items = [new PedidoItem { ProductoId = product.Id, Cantidad = 1, PrecioUnitario = 30 }] };
        sender.Data.Pedidos.Add(order);
        sender.Data.Movimientos.Add(new MovimientoFinanciero { Id = sender.NextId(sender.Data.Movimientos, x => x.Id), Tipo = "Ingreso", Categoria = "Pedidos", Monto = 10, PedidoId = order.Id, Descripcion = "PRUEBA anticipo " + run });
        var supplier = new Proveedor();
        check(sender.SaveSupplier(supplier, "PRUEBA proveedor " + run, "", "Ficticio", true) is null, "creates fictitious supplier");
        var account = new CuentaPorPagar();
        check(sender.SavePayable(account, supplier.Id, run, "PRUEBA insumos", "Insumos", DateTime.Today, DateTime.Today.AddDays(2), 100, "Ficticio") is null, "creates fictitious payable");
        check(sender.RegisterPayablePayment(account, 25, DateTime.Today, "PRUEBA pago", Guid.NewGuid().ToString()) is null, "creates one linked test payment");
        await sender.SaveAsync();
        await Sync(sender, "sender");
        var receiver = await NewStore("receiver");
        await Sync(receiver, "receiver");
        check(receiver.Data.Productos.Single(x => x.SyncId == product.SyncId).PrecioSugerido == 30, "second SQLite receives uploaded product");
        check(receiver.Data.Clientes.Single(x => x.SyncId == client.SyncId).Nombre == client.Nombre, "second SQLite receives client");
        check(receiver.Data.Presupuestos.Single(x => x.SyncId == quote.SyncId).Items.Count == 1, "real schema accepts quote item payload and second SQLite receives its detail");
        check(receiver.Data.Solicitudes.Single(x => x.SyncId == request.SyncId).Items.Count == 1, "real schema accepts intake item payload and second SQLite receives its detail");
        var receivedOrder = receiver.Data.Pedidos.Single(x => x.SyncId == order.SyncId);
        check(receivedOrder.Items.Count == 1 && receivedOrder.SaldoPendiente == 20, "second SQLite preserves order details and receivable");
        var receivedAccount = receiver.Data.CuentasPorPagar.Single(x => x.SyncId == account.SyncId);
        check(receiver.PayableBalance(receivedAccount) == 75, "second SQLite preserves payable and linked payment");
        var remoteProduct = receiver.Data.Productos.Single(x => x.SyncId == product.SyncId);
        remoteProduct.Nombre += " editado";
        receiver.MarkChanged(remoteProduct);
        await receiver.SaveAsync();
        await Sync(receiver, "receiver");
        await Sync(sender, "sender");
        check(sender.Data.Productos.Single(x => x.SyncId == product.SyncId).Nombre == remoteProduct.Nombre, "sender receives modification from second SQLite");

        product.PrecioSugerido = 35;
        sender.MarkChanged(product);
        await sender.SaveAsync();
        transport.Offline = true;
        var offlineFailed = false;
        try { await cloud.SyncAsync(sender); }
        catch (InvalidOperationException) { offlineFailed = true; }
        transport.Offline = false;
        check(offlineFailed && product.UpdatedAtUtc > product.LastSyncedAtUtc, "connection failure preserves pending local changes");
        transport.LoseProductResponse = true;
        var lostResponse = false;
        try { await cloud.SyncAsync(sender); }
        catch (InvalidOperationException) { lostResponse = true; }
        check(lostResponse && !transport.LoseProductResponse, "lost server response is reported without marking the batch synchronized");
        await Sync(sender, "sender");
        using (var rows = await Send(HttpMethod.Get, "/rest/v1/productos?id=eq." + product.SyncId + "&select=id,precio_sugerido", token))
        {
            check(rows.IsSuccessStatusCode, "can verify real upsert result");
            using var json = JsonDocument.Parse(await rows.Content.ReadAsStringAsync());
            check(json.RootElement.GetArrayLength() == 1 && json.RootElement[0].GetProperty("precio_sugerido").GetDecimal() == 35, "retry after lost response keeps exactly one UUID with intended value");
        }
        var payment = sender.PayablePayments(account).Single();
        check(sender.RemoveMovement(payment, true) is null, "test payment cancellation is accepted locally");
        await sender.SaveAsync();
        await Sync(sender, "sender");
        await Sync(receiver, "receiver");
        check(receiver.PayableBalance(receivedAccount) == 100, "cancellation reaches second SQLite and restores payable balance");
        using (var hidden = await Send(HttpMethod.Get, "/rest/v1/clientes?select=id", outsider))
        {
            using var json = JsonDocument.Parse(await hidden.Content.ReadAsStringAsync());
            check(hidden.IsSuccessStatusCode && json.RootElement.GetArrayLength() == 0, "unprovisioned account cannot see actual private test rows");
        }
        FileSystem.AppDataDirectory = Path.Combine(root, "receiver");
        await receiver.PauseCloudSyncAsync();
        FileSystem.AppDataDirectory = Path.Combine(root, "sender");
        await sender.PauseCloudSyncAsync();
        Console.WriteLine("PASS: real sandbox synchronization exercised with two independent SQLite databases; production host blocked by transport; both test stores paused after validation.");
    }

    private sealed class SandboxAuth(string token) : ISupabaseAuthSessionService
    {
        public Task<string> GetValidAccessTokenAsync(TaliConfig config, CancellationToken cancellationToken = default)
        {
            if (config.SupabaseUrl != "https://" + Host || config.NegocioSyncId != Business) throw new InvalidOperationException("Non-sandbox configuration blocked.");
            return Task.FromResult(token);
        }
    }

    private sealed class SandboxTransport : DelegatingHandler
    {
        public SandboxTransport() : base(new HttpClientHandler { AllowAutoRedirect = false }) { }
        public int Requests { get; private set; }
        public bool Offline { get; set; }
        public bool LoseProductResponse { get; set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            if (uri.Scheme != "https" || uri.Host != Host || uri.Port != 443
                || !(uri.AbsolutePath.StartsWith("/rest/v1/") || uri.AbsolutePath == "/auth/v1/token"))
                throw new InvalidOperationException("Non-sandbox request blocked before network.");
            Requests++;
            if (Offline) throw new HttpRequestException("Simulated offline connection.");
            var response = await base.SendAsync(request, cancellationToken);
            if (LoseProductResponse && request.Method == HttpMethod.Post && uri.AbsolutePath == "/rest/v1/productos" && response.IsSuccessStatusCode)
            {
                LoseProductResponse = false;
                response.Dispose();
                throw new HttpRequestException("Simulated lost response after confirmed sandbox write.");
            }
            return response;
        }
    }
}
