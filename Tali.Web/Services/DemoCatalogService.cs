using Tali.Web.Models;

namespace Tali.Web.Services;

public sealed class DemoCatalogService : ICatalogService
{
    public bool IsDemo => true;

    public static readonly IReadOnlyList<CatalogProduct> Products = new[]
    {
        Product(1, "Bolso Brisa", "Bandoleras", 125000),
        Product(2, "Mini bolso Aurora", "Bolsos de mano", 95000),
        Product(3, "Bolso Miel", "Bolsos de mano", 145000),
        Product(4, "Bolso Océano", "Bolsos de mano", 135000),
        Product(5, "Mochila Arena", "Mochilas", 165000),
        Product(6, "Bolso Tierra", "Bolsos de mano", 115000),
        Product(7, "Bandolera Duna", "Bandoleras", 130000),
        Product(8, "Bandolera Arcoíris", "Bandoleras", 110000)
    };

    public Task<IReadOnlyList<CatalogProduct>> GetProductsAsync() => Task.FromResult(Products);

    // A demo request never leaves this process and never creates an order.
    public Task SubmitOrderAsync(CustomerOrderRequest customer, IReadOnlyList<CartItem> cart)
    {
        if (cart.Count == 0 || cart.Any(x => !x.Product.Id.StartsWith("demo-") || x.Quantity < 1))
            throw new InvalidOperationException("El carrito de demostración no es válido.");
        return Task.CompletedTask;
    }

    private static CatalogProduct Product(int index, string name, string category, decimal price) =>
        new() { Id = $"demo-{index}", Nombre = name, Categoria = category, PrecioSugerido = price };
}
