namespace Tali.Web.Models;

public sealed class CatalogProduct
{
    public string Id { get; set; } = "";
    public string Nombre { get; set; } = "";
    public string Categoria { get; set; } = "";
    public decimal PrecioSugerido { get; set; }
    public decimal PrecioMayorista { get; set; }
    public string FotoUrl { get; set; } = "";
    public bool Activo { get; set; } = true;
}

public sealed class CartItem
{
    public CatalogProduct Product { get; set; } = new();
    public int Quantity { get; set; } = 1;
    public string Personalizacion { get; set; } = "";
    public decimal UnitPrice => Product.PrecioSugerido;
    public decimal Total => UnitPrice * Quantity;
}

public sealed class CustomerOrderRequest
{
    public string RequestToken { get; set; } = Guid.NewGuid().ToString("D");
    public string CustomerName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string Notes { get; set; } = "";
}
