using Xunit;

namespace Shop.Tests;

public class OrderServiceTests
{
    private readonly OrderService service = new();

    private static Order Order(CustomerTier tier, params OrderLine[] lines) => new(tier, lines);

    [Fact]
    public void A_small_order_has_no_discount()
    {
        Assert.Equal(45m, service.CalculateTotal(Order(CustomerTier.Standard, new OrderLine("A", 3, 15m))));
    }

    [Fact]
    public void A_bulk_line_gets_5_percent()
    {
        Assert.Equal(114m, service.CalculateTotal(Order(CustomerTier.Standard, new OrderLine("A", 12, 10m))));
    }

    [Fact]
    public void A_large_order_gets_10_percent()
    {
        Assert.Equal(225m, service.CalculateTotal(Order(CustomerTier.Standard, new OrderLine("A", 5, 50m))));
    }

    [Fact]
    public void The_volume_discount_is_checked_after_the_bulk_discount()
    {
        Assert.Equal(190m, service.CalculateTotal(Order(CustomerTier.Standard, new OrderLine("A", 10, 20m))));
    }

    [Fact]
    public void Gold_customers_get_3_percent_on_top()
    {
        Assert.Equal(218.25m, service.CalculateTotal(Order(CustomerTier.Gold, new OrderLine("A", 5, 50m))));
    }

    [Fact]
    public void The_total_is_rounded_to_2_decimal_places()
    {
        Assert.Equal(32.33m, service.CalculateTotal(Order(CustomerTier.Gold, new OrderLine("A", 1, 33.33m))));
    }

    [Fact]
    public void All_discounts_together()
    {
        // 20 x 15 = 300, bulk 15 -> 285, volume 28.50 -> 256.50, loyalty 7.695 -> 248.805
        Assert.Equal(248.81m, service.CalculateTotal(Order(CustomerTier.Gold, new OrderLine("A", 20, 15m))));
    }

    [Fact]
    public void An_empty_order_costs_nothing()
    {
        Assert.Equal(0m, service.CalculateTotal(Order(CustomerTier.Gold)));
    }
}
