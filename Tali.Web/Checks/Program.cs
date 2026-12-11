using Tali.Web.Services;
using Tali.Web.Models;

var passed = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new Exception($"FAIL: {name}");
    Console.WriteLine($"PASS: {name}"); passed++;
}
async Task Reject(Func<Task> action, string name)
{
    try { await action(); } catch (InvalidOperationException) { Check(true, name); return; }
    throw new Exception($"FAIL: {name}");
}

var demo = new DemoCatalogService();
var products = await demo.GetProductsAsync();
Check(demo.IsDemo && products.Count == 8, "Explicit demo catalog contains eight products");
Check(products.All(p => p.Id.StartsWith("demo-") && p.PrecioSugerido > 0 && !p.FotoUrl.Contains("http")), "Demo IDs/prices/local imagery");
Check(products.Select(p => p.Id).Distinct().Count() == 8, "Unique product IDs");
var cart = new StorefrontState();
Check(cart.Total == 0 && cart.Count == 0, "Initially empty");
cart.Add(products[0]); cart.Add(products[0]);
Check(cart.Items.Count == 1 && cart.Count == 2 && cart.Total == 250000, "Duplicate add combines quantities");
cart.Add(products[1]);
Check(cart.Items.Count == 2 && cart.Count == 3 && cart.Total == 345000, "Mixed product total");
cart.ChangeQuantity(cart.Items[0], -1);
Check(cart.Total == 220000 && cart.Count == 2, "Decrement recalculates total");
cart.Remove(cart.Items[1]);
Check(cart.Items.Count == 1 && cart.Total == 125000, "Explicit remove recalculates total");
cart.ChangeQuantity(cart.Items[0], -1);
Check(cart.Items.Count == 0 && cart.Total == 0, "Zero quantity removes product");
cart.Add(products[2]); cart.ChangeQuantity(cart.Items[0], 150);
Check(cart.Count == 99, "Quantity limited to 99");
cart.Clear();
Check(cart.Count == 0 && cart.Total == 0, "Clear resets totals");
Check(StorefrontState.Filter(products, "  brisa  ", "", "featured").Single().Id == "demo-1", "Trimmed search");
Check(StorefrontState.Filter(products, "OCEANO", "", "featured").Single().Id == "demo-4", "Accent/case insensitive search");
Check(StorefrontState.Filter(products, "", "Bandoleras", "featured").Count() == 3, "Category filter");
Check(StorefrontState.Filter(products, "duna", "Bandoleras", "featured").Count() == 1, "Combined search and category");
Check(!StorefrontState.Filter(products, "océano", "Mochilas", "featured").Any(), "Combined empty state");
Check(!StorefrontState.Filter(products, "zz-no-product", "", "featured").Any(), "Unknown search empty state");
Check(StorefrontState.Filter(products, "", "", "featured").Count() == 8, "Reset filters restores collection");
Check(StorefrontState.Filter(products, "", "", "price-asc").First().PrecioSugerido == 95000, "Ascending price");
Check(StorefrontState.Filter(products, "", "", "price-desc").First().PrecioSugerido == 165000, "Descending price");
await Reject(() => demo.SubmitOrderAsync(new(), cart.Items), "Demo rejects empty checkout");
cart.Add(products[0]);
await demo.SubmitOrderAsync(new(), cart.Items);
Check(cart.Count == 1, "Demo service completes without customer information or state mutation");
await Reject(() => demo.SubmitOrderAsync(new(), new[] { new CartItem { Product = new CatalogProduct { Id = "real-id" } } }), "Demo rejects production IDs");

var handler = new RejectNetworkHandler();
var production = new SupabaseCatalogService(new HttpClient(handler));
Check(!production.IsDemo, "Production service remains distinct");
await Reject(() => production.SubmitOrderAsync(new(), cart.Items), "Production rejects demo IDs before network");
Check(handler.Calls == 0, "No HTTP requests in isolation checks");

await ProductionIntakeChecks.RunAsync(Check);

Console.WriteLine($"{passed} checks passed; no network requests performed.");

sealed class RejectNetworkHandler : HttpMessageHandler
{
    public int Calls { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Calls++;
        throw new Exception("Network request prohibited in focused checks.");
    }
}
