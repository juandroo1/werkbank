using Xunit;

namespace Shop.Tests;

public class StockTests
{
    private static readonly DateTimeOffset Noon = new(2026, 6, 6, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Reserve_and_confirm()
    {
        var stock = new Stock();
        stock.Receive("jersey-m", 5);
        var id = stock.Reserve("jersey-m", 2, Noon);
        Assert.Equal(3, stock.Available("jersey-m", Noon));
        stock.Confirm(id, 2, Noon.AddMinutes(3));
        Assert.Equal(3, stock.OnHand("jersey-m"));
        Assert.Equal(3, stock.Available("jersey-m", Noon.AddMinutes(3)));
    }

    [Fact]
    public void Not_enough_stock()
    {
        var stock = new Stock();
        stock.Receive("ball", 1);
        Assert.Throws<OutOfStockException>(() => stock.Reserve("ball", 2, Noon));
    }

    [Fact]
    public void An_abandoned_cart_frees_the_stock()
    {
        var stock = new Stock();
        stock.Receive("jersey-m", 2);
        stock.Reserve("jersey-m", 2, Noon);
        Assert.Equal(2, stock.Available("jersey-m", Noon.AddMinutes(20)));
    }
}
