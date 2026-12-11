using Tali.Web.Models;

namespace Tali.Web.Services;

public interface ICatalogService
{
    bool IsDemo { get; }
    string? CheckoutUrl => null;
    Task<IReadOnlyList<CatalogProduct>> GetProductsAsync();
    Task SubmitOrderAsync(CustomerOrderRequest customer, IReadOnlyList<CartItem> cart);
}
