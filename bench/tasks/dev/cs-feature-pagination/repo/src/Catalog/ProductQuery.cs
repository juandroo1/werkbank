namespace Catalog;

/// <summary>Filters and sorts the product list for the shop pages.</summary>
public static class ProductQuery
{
    public static IEnumerable<Product> InCategory(this IEnumerable<Product> products, string category) =>
        products.Where(product => string.Equals(product.Category, category, StringComparison.OrdinalIgnoreCase));

    public static IEnumerable<Product> CheapestFirst(this IEnumerable<Product> products) =>
        products.OrderBy(product => product.Price).ThenBy(product => product.Sku, StringComparer.Ordinal);
}
