using System.Globalization;
using Tali.Web.Models;

namespace Tali.Web.Services;

public sealed class StorefrontState
{
    private readonly List<CartItem> items = [];
    public IReadOnlyList<CartItem> Items => items;
    public int Count => items.Sum(x => x.Quantity);
    public decimal Total => items.Sum(x => x.Total);

    public void Add(CatalogProduct product)
    {
        var item = items.FirstOrDefault(x => x.Product.Id == product.Id);
        if (item is null) items.Add(new CartItem { Product = product });
        else ChangeQuantity(item, 1);
    }

    public void ChangeQuantity(CartItem item, int delta)
    {
        if (!items.Contains(item)) return;
        var next = item.Quantity + delta;
        if (next <= 0) items.Remove(item);
        else item.Quantity = Math.Min(99, next);
    }

    public void Remove(CartItem item) => items.Remove(item);
    public void Clear() => items.Clear();

    public static IEnumerable<CatalogProduct> Filter(IEnumerable<CatalogProduct> products, string search, string category, string sort)
    {
        var query = products.Where(x =>
            (string.IsNullOrEmpty(category) || x.Categoria == category) &&
            (Matches(x.Nombre, search.Trim()) || Matches(x.Categoria, search.Trim())));
        return sort switch
        {
            "price-asc" => query.OrderBy(x => x.PrecioSugerido),
            "price-desc" => query.OrderByDescending(x => x.PrecioSugerido),
            "name" => query.OrderBy(x => x.Nombre),
            _ => query
        };
    }

    private static bool Matches(string value, string search) =>
        CultureInfo.GetCultureInfo("es-CO").CompareInfo.IndexOf(value, search,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
}
