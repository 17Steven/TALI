using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tali.Web.Models;

namespace Tali.Web.Services;

public sealed class SupabaseCatalogService : ICatalogService
{
    private readonly HttpClient http;
    private readonly string SupabaseUrl;
    private readonly string SupabaseKey;
    public bool IsDemo => false;
    public string? CheckoutUrl { get; private set; }

    public SupabaseCatalogService(HttpClient http) : this(http,
        "https://xmuzcghlzbzdvhfvsncr.supabase.co", "sb_publishable_fz1UvvUDlX_1wAEMFpJcog_w0na3FWO") { }

    public SupabaseCatalogService(HttpClient http, string? supabaseUrl, string? publicKey)
    {
        if (!Uri.TryCreate(supabaseUrl, UriKind.Absolute, out var uri) || uri.Scheme != "https"
            || !uri.Host.EndsWith(".supabase.co", StringComparison.OrdinalIgnoreCase) || !uri.IsDefaultPort
            || !string.IsNullOrEmpty(uri.UserInfo) || uri.AbsolutePath != "/" || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment) || string.IsNullOrWhiteSpace(publicKey)
            || publicKey.StartsWith("sb_secret_", StringComparison.OrdinalIgnoreCase)
            || publicKey.Contains("service_role", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Configura una URL HTTPS de Supabase y una clave pública para la tienda.");
        if (!publicKey.StartsWith("sb_publishable_", StringComparison.Ordinal))
        {
            try
            {
                var encoded = publicKey.Split('.')[1].Replace('-', '+').Replace('_', '/');
                using var claims = JsonDocument.Parse(Convert.FromBase64String(encoded.PadRight((encoded.Length + 3) / 4 * 4, '=')));
                if (claims.RootElement.GetProperty("role").GetString() != "anon") throw new FormatException();
            }
            catch { throw new InvalidOperationException("La tienda solo admite una clave publishable o un JWT anon."); }
        }
        this.http = http; SupabaseUrl = supabaseUrl.TrimEnd('/'); SupabaseKey = publicKey;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<IReadOnlyList<CatalogProduct>> GetProductsAsync()
    {
        using var request = CreateRequest(HttpMethod.Get, "productos?select=id,nombre,categoria,precio_sugerido,precio_mayorista,foto_url,activo&activo=eq.true&deleted_at=is.null&order=nombre.asc");
        using var response = await http.SendAsync(request);
        await EnsureSuccessAsync(response, "cargar catálogo");
        var products = await response.Content.ReadFromJsonAsync<List<CatalogProduct>>(JsonOptions) ?? [];
        return products;
    }

    public async Task SubmitOrderAsync(CustomerOrderRequest customer, IReadOnlyList<CartItem> cart)
    {
        if (cart.Any(item => item.Product.Id.StartsWith("demo-", StringComparison.Ordinal)))
            throw new InvalidOperationException("Los productos de demostración no se pueden enviar a producción.");

        if (cart.Count == 0)
            throw new InvalidOperationException("Agrega al menos un producto al carrito.");

        if (!Guid.TryParse(customer.RequestToken, out _) || string.IsNullOrWhiteSpace(customer.CustomerName)
            || customer.CustomerName.Trim().Length > 120 || customer.Phone.Trim().Length is < 5 or > 40
            || customer.Email.Length > 254 || customer.Notes.Length > 2000 || cart.Count > 50
            || cart.Any(x => !Guid.TryParse(x.Product.Id, out _) || x.Quantity is < 1 or > 99 || x.Personalizacion.Length > 1000))
            throw new InvalidOperationException("Revisa los datos de contacto y los productos seleccionados.");

        var payload = new
        {
            p_token = customer.RequestToken,
            p_payload = new
            {
                customer_name = customer.CustomerName.Trim(), phone = customer.Phone.Trim(),
                email = customer.Email.Trim(), notes = customer.Notes.Trim(),
                items = cart.Select(item => new
                {
                    product_id = item.Product.Id, quantity = item.Quantity,
                    personalization = item.Personalizacion.Trim()
                }).ToList()
            }
        };
        using var message = CreateRequest(HttpMethod.Post, "rpc/tali_submit_web_order", payload);
        using var response = await http.SendAsync(message);
        await EnsureSuccessAsync(response, "enviar la solicitud");
        var requestId = await response.Content.ReadFromJsonAsync<string>();
        if (!Guid.TryParse(requestId, out _))
            throw new InvalidOperationException("El servidor no confirmó la solicitud. Conserva tu selección y vuelve a intentar.");
        using var checkoutRequest = new HttpRequestMessage(HttpMethod.Post, $"{SupabaseUrl}/functions/v1/wompi-checkout");
        checkoutRequest.Headers.Add("apikey", SupabaseKey);
        checkoutRequest.Content = JsonContent.Create(new { request_id = requestId, token = customer.RequestToken });
        using var checkoutResponse = await http.SendAsync(checkoutRequest);
        await EnsureSuccessAsync(checkoutResponse, "preparar el pago");
        using var checkout = JsonDocument.Parse(await checkoutResponse.Content.ReadAsStringAsync());
        if (checkout.RootElement.GetProperty("status").GetString() == "APPROVED") { CheckoutUrl = null; return; }
        var url = checkout.RootElement.GetProperty("checkout_url").GetString();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var destination) || destination.Scheme != "https"
            || destination.Host != "checkout.wompi.co" || !destination.IsDefaultPort || !string.IsNullOrEmpty(destination.UserInfo))
            throw new InvalidOperationException("No se recibió un enlace de pago válido.");
        CheckoutUrl = url;
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path, object? body = null, string prefer = "return=minimal")
    {
        var message = new HttpRequestMessage(method, $"{SupabaseUrl}/rest/v1/{path}");
        message.Headers.Add("apikey", SupabaseKey);
        if (SupabaseKey.StartsWith("eyJ", StringComparison.Ordinal))
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", SupabaseKey);
        message.Headers.Add("Prefer", prefer);
        if (body is not null)
            message.Content = JsonContent.Create(body, options: JsonOptions);
        return message;
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, string action)
    {
        if (response.IsSuccessStatusCode)
            return;

        throw new InvalidOperationException($"No fue posible {action}. Tu selección se conserva para volver a intentar.");
    }

}
