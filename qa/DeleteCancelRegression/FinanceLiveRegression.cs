using System.Net.Http.Json;
using System.Text.Json;
using Tali.Mobile.Models;
using Tali.Mobile.Services;

internal static class FinanceLiveRegression
{
    public static async Task RunAsync(Action<bool, string> check, string root)
    {
        using var env = JsonDocument.Parse(await File.ReadAllTextAsync("artifacts/supabase-test-20261209/environment.json"));
        var url = env.RootElement.GetProperty("ProjectUrl").GetString()!;
        var key = env.RootElement.GetProperty("PublishableKey").GetString()!;
        check(url == "https://" + SupabaseSandboxRegression.Host, "Prueba financiera bloquea producción");
        using var location = JsonDocument.Parse(await File.ReadAllTextAsync("artifacts/supabase-test-20261209/private-location.json"));
        using var secret = JsonDocument.Parse(await File.ReadAllTextAsync(location.RootElement.GetProperty("CredentialsPath").GetString()!));
        using var http = new HttpClient(new TestTransport()) { Timeout = TimeSpan.FromSeconds(45) };
        http.DefaultRequestHeaders.Add("apikey", key);
        using var response = await http.PostAsJsonAsync(url + "/auth/v1/token?grant_type=password", new {
            email = secret.RootElement.GetProperty("AuthorizedUserEmail").GetString(), password = secret.RootElement.GetProperty("AuthPassword").GetString() });
        response.EnsureSuccessStatusCode();
        using var session = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var auth = new Auth(session.RootElement.GetProperty("access_token").GetString()!);
        http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", session.RootElement.GetProperty("access_token").GetString()!);
        var cloud = new TaliSupabaseSyncService(http, auth);
        async Task<TaliStore> NewStore(string name) {
            FileSystem.AppDataDirectory = Path.Combine(root, name); Directory.CreateDirectory(FileSystem.AppDataDirectory);
            var store = new TaliStore(); await store.LoadAsync();
            store.Data.Config.SupabaseUrl = url; store.Data.Config.SupabaseAnonKey = key; store.Data.Config.NegocioSyncId = SupabaseSandboxRegression.Business;
            await store.ActivateAuthenticatedSyncAsync(auth);
            check((await cloud.SyncAsync(store)).Success, "Descarga inicial de SQLite " + name); return store;
        }
        var a = await NewStore("finance-a");
        var product = a.Data.Productos.First(x => !x.DeletedAtUtc.HasValue);
        var sale = Guid.NewGuid().ToString();
        check(a.RegisterDirectSale([new(product.SyncId, product.Nombre, 2, 45)], DateTime.Today, "PRUEBA", "Efectivo", sale) is null, "Venta ficticia preparada sin pedido");
        var card = new Proveedor(); a.SaveFinanceAccount(card, "PRUEBA tarjeta " + sale[..8], new FinanceDetails { Kind = "Card", CreditLimit = 1000, MonthlyRate = 2 });
        check(a.RegisterCardPurchase(card, "PRUEBA compra", 300, 3, 2, DateTime.Today, DateTime.Today, Guid.NewGuid().ToString()) is null, "Compra con intereses preparada");
        var recurring = new Proveedor();
        a.SaveFinanceAccount(recurring, "PRUEBA servicio " + sale[..8], new FinanceDetails { Kind = "Recurring", Start = DateTime.Today });
        await a.SaveAsync();
        check((await cloud.SyncAsync(a)).Success, "Servidor acepta venta, tarjeta, cuotas y gasto variable");
        var b = await NewStore("finance-b");
        check(b.Data.Movimientos.Single(x => x.SyncId == sale).ExtraJson == a.Data.Movimientos.Single(x => x.SyncId == sale).ExtraJson, "Segundo SQLite recibe detalle completo de venta");
        var remoteCard = b.Data.Proveedores.Single(x => x.SyncId == card.SyncId);
        check(remoteCard.ExtraJson == card.ExtraJson && b.CardPrincipalOutstanding(remoteCard) == 300, "Segundo SQLite recibe tarjeta y capital correcto");
        var variable = b.Data.CuentasPorPagar.First(x => x.ProveedorId == b.Data.Proveedores.Single(p => p.SyncId == recurring.SyncId).Id);
        check(b.PayableStatus(variable) == "Completar importe", "Servidor conserva importe variable sin convertirlo en pagado");
        check(b.GenerateRecurringExpenses(DateTime.Today) == 0, "Segundo dispositivo no duplica períodos generados");
        var installment = b.Data.CuentasPorPagar.First(x => x.ProveedorId == remoteCard.Id);
        check(b.RegisterPayablePayment(installment, 10, DateTime.Today, "PRUEBA abono", Guid.NewGuid().ToString()) is null, "Abono en segundo dispositivo");
        await b.SaveAsync(); check((await cloud.SyncAsync(b)).Success && (await cloud.SyncAsync(a)).Success, "Abono viaja de vuelta al primer SQLite");
        check(a.CardPrincipalOutstanding(card) == b.CardPrincipalOutstanding(remoteCard) && a.CardPrincipalOutstanding(card) < 300, "Ambos dispositivos calculan mismo capital tras pagar intereses");
        check((await cloud.SyncAsync(a)).Success && a.Data.Movimientos.Count(x => x.SyncId == sale) == 1, "Reconciliación repetida no duplica venta");
        var remoteRows = await http.GetFromJsonAsync<List<System.Text.Json.Nodes.JsonObject>>(url + "/rest/v1/movimientos_financieros?id=eq." + sale);
        var oldPayload = remoteRows!.Single(); oldPayload.Remove("extra_json");
        using var legacy = new HttpRequestMessage(HttpMethod.Post, url + "/rest/v1/movimientos_financieros?on_conflict=id") {
            Content = JsonContent.Create(new[] { oldPayload }) };
        legacy.Headers.Add("Prefer", "resolution=merge-duplicates");
        using var legacyResponse = await http.SendAsync(legacy); legacyResponse.EnsureSuccessStatusCode();
        var preserved = await http.GetFromJsonAsync<List<System.Text.Json.Nodes.JsonObject>>(url + "/rest/v1/movimientos_financieros?id=eq." + sale);
        check(preserved!.Single()["extra_json"]!.GetValue<string>() == a.Data.Movimientos.Single(x => x.SyncId == sale).ExtraJson, "Upsert de APK anterior conserva detalle de venta");
    }
    private sealed class Auth(string token) : ISupabaseAuthSessionService {
        public string AccessRole => "admin";
        public Task<string> GetValidAccessTokenAsync(TaliConfig config, CancellationToken cancellationToken = default) => Task.FromResult(token);
    }
    private sealed class TestTransport : DelegatingHandler {
        public TestTransport() : base(new HttpClientHandler { AllowAutoRedirect = false }) { }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) {
            if (request.RequestUri is not { Scheme: "https", Port: 443 } uri || uri.Host != SupabaseSandboxRegression.Host) throw new InvalidOperationException("Solo Supabase de pruebas.");
            return base.SendAsync(request, token);
        }
    }
}
