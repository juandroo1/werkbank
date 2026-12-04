using Xunit;

namespace Catalog.Tests;

public class ProductQueryTests
{
    private static readonly Product[] Products =
    [
        new("M-2", "Bear Mug", "mugs", 18m),
        new("P-1", "Tram Poster", "posters", 25m),
        new("M-1", "Clock Tower Mug", "Mugs", 18m),
        new("C-1", "Bern Map", "maps", 12m),
    ];

    [Fact]
    public void Filters_by_category_ignoring_case()
    {
        Assert.Equal(new[] { "M-2", "M-1" }, Products.InCategory("MUGS").Select(product => product.Sku));
    }

    [Fact]
    public void Sorts_by_price_then_sku()
    {
        Assert.Equal(new[] { "C-1", "M-1", "M-2", "P-1" }, Products.CheapestFirst().Select(product => product.Sku));
    }
}
