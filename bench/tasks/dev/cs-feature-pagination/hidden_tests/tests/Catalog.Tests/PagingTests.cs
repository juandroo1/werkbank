using Xunit;

namespace Catalog.Tests;

public class PagingTests
{
    private static readonly int[] Numbers = [.. Enumerable.Range(1, 25)];

    [Fact]
    public void First_page()
    {
        var page = Numbers.Paginate(1, 10);
        Assert.Equal(Enumerable.Range(1, 10), page.Items);
        Assert.Equal(1, page.PageNumber);
        Assert.Equal(10, page.PageSize);
        Assert.Equal(25, page.TotalItems);
        Assert.Equal(3, page.TotalPages);
        Assert.False(page.HasPrevious);
        Assert.True(page.HasNext);
    }

    [Fact]
    public void The_last_page_is_partial()
    {
        var page = Numbers.Paginate(3, 10);
        Assert.Equal(Enumerable.Range(21, 5), page.Items);
        Assert.True(page.HasPrevious);
        Assert.False(page.HasNext);
    }

    [Fact]
    public void A_page_after_the_last_is_empty_but_the_counts_stay()
    {
        var page = Numbers.Paginate(5, 10);
        Assert.Empty(page.Items);
        Assert.Equal(25, page.TotalItems);
        Assert.Equal(3, page.TotalPages);
        Assert.True(page.HasPrevious);
        Assert.False(page.HasNext);
    }

    [Fact]
    public void An_empty_source_has_no_pages()
    {
        var page = Array.Empty<int>().Paginate(1, 10);
        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalItems);
        Assert.Equal(0, page.TotalPages);
        Assert.False(page.HasPrevious);
        Assert.False(page.HasNext);
    }

    [Fact]
    public void An_exact_multiple_of_the_page_size()
    {
        var page = Numbers.Take(20).Paginate(2, 10);
        Assert.Equal(2, page.TotalPages);
        Assert.Equal(Enumerable.Range(11, 10), page.Items);
        Assert.False(page.HasNext);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public void Invalid_arguments_throw(int pageNumber, int pageSize)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Numbers.Paginate(pageNumber, pageSize));
    }

    [Fact]
    public void A_page_size_of_100_is_allowed()
    {
        Assert.Equal(25, Numbers.Paginate(1, 100).Items.Count);
    }

    [Fact]
    public void A_null_source_throws()
    {
        Assert.Throws<ArgumentNullException>(() => ((IEnumerable<int>)null!).Paginate(1, 10));
    }

    [Fact]
    public void The_source_is_enumerated_once()
    {
        var source = new CountingSource(Numbers);
        var page = source.Paginate(2, 10);
        Assert.Equal(Enumerable.Range(11, 10), page.Items);
        Assert.Equal(1, source.Enumerations);
    }

    [Fact]
    public void Works_with_the_product_query()
    {
        Product[] products = [new("B-1", "Bern Map", "maps", 12m), new("B-2", "Bear Mug", "mugs", 18m), new("B-3", "Tram Poster", "posters", 25m)];
        var page = products.CheapestFirst().Paginate(2, 2);
        Assert.Equal(new[] { "B-3" }, page.Items.Select(product => product.Sku));
        Assert.Equal(2, page.TotalPages);
    }

    private sealed class CountingSource(IEnumerable<int> items) : IEnumerable<int>
    {
        public int Enumerations { get; private set; }

        public IEnumerator<int> GetEnumerator()
        {
            Enumerations++;
            return items.GetEnumerator();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
