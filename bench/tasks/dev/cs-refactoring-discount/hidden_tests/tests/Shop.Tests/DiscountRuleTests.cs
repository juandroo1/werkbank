using Xunit;

namespace Shop.Tests;

public class DiscountRuleTests
{
    private static Order Order(CustomerTier tier, params OrderLine[] lines) => new(tier, lines);

    [Fact]
    public void Bulk_discount_takes_5_percent_of_lines_with_at_least_10_pieces()
    {
        var order = Order(CustomerTier.Standard, new OrderLine("A", 10, 2m), new OrderLine("B", 9, 10m));
        Assert.Equal(1m, new BulkDiscount().Discount(order, 110m));
    }

    [Fact]
    public void Volume_discount_applies_from_200_on_the_current_amount()
    {
        var order = Order(CustomerTier.Standard, new OrderLine("A", 1, 500m));
        Assert.Equal(20m, new VolumeDiscount().Discount(order, 200m));
        Assert.Equal(0m, new VolumeDiscount().Discount(order, 199.99m));
    }

    [Fact]
    public void Loyalty_discount_is_only_for_gold_customers()
    {
        var line = new OrderLine("A", 1, 100m);
        Assert.Equal(3m, new LoyaltyDiscount().Discount(Order(CustomerTier.Gold, line), 100m));
        Assert.Equal(0m, new LoyaltyDiscount().Discount(Order(CustomerTier.Standard, line), 100m));
    }

    [Fact]
    public void Rules_do_not_round()
    {
        Assert.Equal(0.015m, new LoyaltyDiscount().Discount(Order(CustomerTier.Gold, new OrderLine("A", 1, 0.5m)), 0.5m));
    }

    [Fact]
    public void Rules_apply_in_the_given_order_on_the_amount_left()
    {
        // Loyalty first: 210 - 6.30 = 203.70, then volume: 203.70 - 20.37 = 183.33.
        var service = new OrderService([new LoyaltyDiscount(), new VolumeDiscount()]);
        Assert.Equal(183.33m, service.CalculateTotal(Order(CustomerTier.Gold, new OrderLine("A", 1, 210m))));
    }

    [Fact]
    public void Without_rules_the_total_is_the_subtotal()
    {
        Assert.Equal(300m, new OrderService([]).CalculateTotal(Order(CustomerTier.Gold, new OrderLine("A", 20, 15m))));
    }

    [Fact]
    public void A_new_rule_needs_no_change_to_the_service()
    {
        var service = new OrderService([new FixedDiscount(5m), new VolumeDiscount()]);
        Assert.Equal(45m, service.CalculateTotal(Order(CustomerTier.Standard, new OrderLine("A", 1, 50m))));
    }

    [Fact]
    public void The_default_service_uses_bulk_volume_and_loyalty_in_this_order()
    {
        var order = Order(CustomerTier.Gold, new OrderLine("A", 20, 15m));
        var explicitRules = new OrderService([new BulkDiscount(), new VolumeDiscount(), new LoyaltyDiscount()]);
        Assert.Equal(explicitRules.CalculateTotal(order), new OrderService().CalculateTotal(order));
    }

    private sealed class FixedDiscount(decimal value) : IDiscountRule
    {
        public decimal Discount(Order order, decimal amount) => Math.Min(value, amount);
    }
}
