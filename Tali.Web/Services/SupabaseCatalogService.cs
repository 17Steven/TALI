using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tali.Web.Models;

namespace Tali.Web.Services;

public sealed class SupabaseCatalogService(HttpClient http) : ICatalogService
{
    public bool IsDemo => false;

    private const string SupabaseUrl = "https://xmuzcghlzbzdvhfvsncr.supabase.co";
    private const string SupabaseKey = "sb_publishable_fz1UvvUDlX_1wAEMFpJcog_w0na3FWO";
    private const string BusinessId = "123966e7-dfb6-471e-9f75-308d5bdae073";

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

        var summary = string.Join("; ", cart.Select(item => $"{item.Product.Nombre} x{item.Quantity}"));
        var personalization = string.Join("; ", cart.Where(item => !string.IsNullOrWhiteSpace(item.Personalizacion)).Select(item => $"{item.Product.Nombre}: {item.Personalizacion}"));
        var quantity = cart.Sum(item => item.Quantity);

        var requestPayload = new
        {
            negocio_id = BusinessId,
            cliente_nombre = customer.CustomerName.Trim(),
            cliente_telefono = customer.Phone.Trim(),
            cliente_email = customer.Email.Trim(),
            producto_solicitado = summary,
            personalizacion = personalization,
            cantidad = quantity,
            estado = "Pendiente",
            notas_cliente = customer.Notes.Trim(),
            notas_gestion = ""
        };

        using var orderMessage = CreateRequest(HttpMethod.Post, "solicitudes_pedido?select=id", requestPayload, "return=representation");
        using var orderResponse = await http.SendAsync(orderMessage);
        await EnsureSuccessAsync(orderResponse, "crear solicitud");
        var createdRows = await orderResponse.Content.ReadFromJsonAsync<List<CreatedRequestDto>>(JsonOptions) ?? [];
        var requestId = createdRows.FirstOrDefault()?.Id;

        if (string.IsNullOrWhiteSpace(requestId))
            return;

        var itemPayload = cart.Select(item => new
        {
            solicitud_pedido_id = requestId,
            negocio_id = BusinessId,
            producto_id = item.Product.Id,
            cantidad = item.Quantity,
            personalizacion = item.Personalizacion.Trim(),
            precio_unitario = item.UnitPrice
        }).ToList();

        using var itemMessage = CreateRequest(HttpMethod.Post, "solicitud_pedido_items", itemPayload);
        using var itemResponse = await http.SendAsync(itemMessage);
        await EnsureSuccessAsync(itemResponse, "guardar productos del pedido");
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, string path, object? body = null, string prefer = "return=minimal")
    {
        var message = new HttpRequestMessage(method, $"{SupabaseUrl}/rest/v1/{path}");
        message.Headers.Add("apikey", SupabaseKey);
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

        var details = await response.Content.ReadAsStringAsync();
        throw new InvalidOperationException($"No fue posible {action}. {details}");
    }

    private sealed class CreatedRequestDto
    {
        public string Id { get; set; } = "";
    }
}
