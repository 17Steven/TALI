using System.Net;
using System.Text;
using System.Text.Json;
using Tali.Web.Models;
using Tali.Web.Services;

internal static class ProductionIntakeChecks
{
    internal static async Task RunAsync(Action<bool, string> check)
    {
        foreach (var key in new[] { "sb_secret_synthetic", "service_role", "invalid-key" })
        {
            try { _ = new SupabaseCatalogService(new HttpClient(), "https://synthetic.supabase.co", key); check(false, "unsafe key rejected"); }
            catch (InvalidOperationException) { check(true, "storefront configuration rejects private or invalid keys"); }
        }
        var requests = new List<string>();
        var fail = true;
        var invalidResponse = false;
        var checkoutCalls = 0;
        var unsafeCheckout = false;
        var handler = new IntakeHandler(async request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/functions/v1/wompi-checkout"))
            {
                checkoutCalls++;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(unsafeCheckout
                        ? "{\"status\":\"PENDING\",\"checkout_url\":\"https://attacker.example/\"}"
                        : "{\"status\":\"PENDING\",\"checkout_url\":\"https://checkout.wompi.co/p/?reference=synthetic\"}", Encoding.UTF8, "application/json")
                };
            }
            check(request.RequestUri!.AbsolutePath.EndsWith("/rpc/tali_submit_web_order"), "production submits through one atomic RPC");
            check(request.Headers.Contains("apikey") && !request.Headers.Contains("Authorization"), "publishable key is not used as a private bearer token");
            requests.Add(await request.Content!.ReadAsStringAsync());
            return new HttpResponseMessage(fail ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK)
            {
                Content = new StringContent(fail ? "private server diagnostic" : invalidResponse ? "\"unconfirmed\"" : "\"11111111-1111-4111-8111-111111111111\"", Encoding.UTF8, "application/json")
            };
        });
        var service = new SupabaseCatalogService(new HttpClient(handler));
        var customer = new CustomerOrderRequest { CustomerName = " Synthetic customer ", Phone = " 1234567 " };
        var cart = new[] { new CartItem { Product = new CatalogProduct { Id = Guid.NewGuid().ToString(), Nombre = "Synthetic", PrecioSugerido = 1 }, Quantity = 2, Personalizacion = " Blue " } };
        try { await service.SubmitOrderAsync(customer, cart); check(false, "failed submit rejected"); }
        catch (InvalidOperationException error) { check(!error.Message.Contains("private server diagnostic"), "server errors do not disclose raw diagnostic bodies"); }
        fail = false;
        await service.SubmitOrderAsync(customer, cart);
        check(checkoutCalls == 1 && service.CheckoutUrl!.StartsWith("https://checkout.wompi.co/"), "confirmed request prepares a server-signed checkout");
        check(requests.Count == 2 && requests[0] == requests[1], "retry preserves the same idempotency token and payload");
        using var payload = JsonDocument.Parse(requests[1]);
        check(payload.RootElement.GetProperty("p_token").GetString() == customer.RequestToken, "request identity survives failed submission");
        var data = payload.RootElement.GetProperty("p_payload");
        var item = data.GetProperty("items")[0];
        check(!item.TryGetProperty("precio_unitario", out _) && !item.TryGetProperty("unit_price", out _)
            && data.GetProperty("customer_name").GetString() == "Synthetic customer"
            && item.GetProperty("quantity").GetInt32() == 2, "server owns prices and request payload trims contact data");
        check(cart[0].Quantity == 2, "service success does not mutate caller cart");
        var before = requests.Count;
        cart[0].Quantity = 0;
        try { await service.SubmitOrderAsync(customer, cart); check(false, "invalid quantity rejected"); }
        catch (InvalidOperationException) { check(requests.Count == before, "invalid quantity rejected before transport"); }
        cart[0].Quantity = 2;
        customer.Phone = "";
        try { await service.SubmitOrderAsync(customer, cart); check(false, "missing phone rejected"); }
        catch (InvalidOperationException) { check(requests.Count == before, "missing contact rejected before transport"); }
        customer.Phone = "1234567";
        invalidResponse = true;
        try { await service.SubmitOrderAsync(customer, cart); check(false, "unconfirmed result rejected"); }
        catch (InvalidOperationException) { check(true, "invalid RPC confirmation cannot report success"); }
        invalidResponse = false;
        unsafeCheckout = true;
        try { await service.SubmitOrderAsync(customer, cart); check(false, "unsafe checkout rejected"); }
        catch (InvalidOperationException) { check(true, "checkout cannot redirect to an untrusted host"); }
    }

    private sealed class IntakeHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request);
    }
}
