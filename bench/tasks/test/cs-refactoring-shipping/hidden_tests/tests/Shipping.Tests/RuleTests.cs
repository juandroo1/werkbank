using System.Text.RegularExpressions;
using Xunit;

namespace Shipping.Tests;

public class RuleTests
{
    private static Parcel Parcel(ShippingMethod method, decimal weight, bool mountain = false, int length = 40) =>
        new(method, weight, length, 30, 20, mountain);

    public static TheoryData<IShippingRule, ShippingMethod> Rules => new()
    {
        { new EconomyRule(), ShippingMethod.Economy },
        { new PriorityRule(), ShippingMethod.Priority },
        { new ExpressRule(), ShippingMethod.Express },
        { new BulkyRule(), ShippingMethod.Bulky },
        { new PickupRule(), ShippingMethod.Pickup },
    };

    [Theory]
    [MemberData(nameof(Rules))]
    public void Each_rule_has_its_method_and_is_sealed(IShippingRule rule, ShippingMethod method)
    {
        Assert.Equal(method, rule.Method);
        Assert.True(rule.GetType().IsSealed);
        Assert.True(rule.GetType().IsPublic);
    }

    [Fact]
    public void Rules_compute_the_cost_alone()
    {
        Assert.Equal(9.70m, new EconomyRule().Cost(Parcel(ShippingMethod.Economy, 10m)));
        Assert.Equal(20.50m, new EconomyRule().Cost(Parcel(ShippingMethod.Economy, 10.01m)));
        Assert.Equal(12.70m, new PriorityRule().Cost(Parcel(ShippingMethod.Priority, 5m, mountain: true)));
        Assert.Equal(26.50m, new ExpressRule().Cost(Parcel(ShippingMethod.Express, 0.4m)));
        Assert.Equal(31.80m, new ExpressRule().Cost(Parcel(ShippingMethod.Express, 0.4m, mountain: true)));
        Assert.Equal(51.20m, new BulkyRule().Cost(Parcel(ShippingMethod.Bulky, 11.5m, length: 400)));
        Assert.Equal(0m, new PickupRule().Cost(Parcel(ShippingMethod.Pickup, 30m)));
        Assert.Throws<ArgumentException>(() => new PriorityRule().Cost(Parcel(ShippingMethod.Priority, 31m)));
        Assert.Throws<ArgumentException>(() => new EconomyRule().Cost(Parcel(ShippingMethod.Economy, 5m, length: 300)));
    }

    [Fact]
    public void Rules_round_to_5_rappen()
    {
        Assert.Equal(30.25m, new BulkyRule().Cost(Parcel(ShippingMethod.Bulky, 10.33m)));
        Assert.Equal(30.30m, new BulkyRule().Cost(Parcel(ShippingMethod.Bulky, 10.35m)));
        Assert.Equal(30.30m, new ShippingCost().Calculate(Parcel(ShippingMethod.Bulky, 10.35m)));
    }

    private sealed class FlatRule : IShippingRule
    {
        public FlatRule(ShippingMethod method, decimal cost)
        {
            Method = method;
            Flat = cost;
        }

        public ShippingMethod Method { get; }

        public decimal Flat { get; }

        public decimal Cost(Parcel parcel) => Flat;
    }

    [Fact]
    public void Custom_rules()
    {
        var shipping = new ShippingCost([new FlatRule(ShippingMethod.Economy, 4.20m), new PickupRule()]);
        Assert.Equal(4.20m, shipping.Calculate(Parcel(ShippingMethod.Economy, 50m)));
        Assert.Equal(5.00m, shipping.Calculate(Parcel(ShippingMethod.Pickup, 31m)));
        Assert.Throws<NotSupportedException>(() => shipping.Calculate(Parcel(ShippingMethod.Express, 1m)));
    }

    [Fact]
    public void Input_is_still_checked_before_the_rule()
    {
        var shipping = new ShippingCost([new FlatRule(ShippingMethod.Economy, 4.20m)]);
        Assert.Throws<ArgumentException>(() => shipping.Calculate(Parcel(ShippingMethod.Economy, 0m)));
        Assert.Throws<ArgumentNullException>(() => shipping.Calculate(null!));
    }

    [Fact]
    public void Two_rules_for_one_method()
    {
        Assert.Throws<ArgumentException>(() => new ShippingCost([new ExpressRule(), new FlatRule(ShippingMethod.Express, 1m)]));
    }

    [Fact]
    public void No_rules_at_all()
    {
        var shipping = new ShippingCost([]);
        Assert.Throws<NotSupportedException>(() => shipping.Calculate(Parcel(ShippingMethod.Pickup, 1m)));
    }

    [Fact]
    public void The_switch_is_gone()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Join(directory.FullName, "Shipping.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        var code = File.ReadAllText(Path.Join(directory.FullName, "src", "Shipping", "ShippingCost.cs"));
        Assert.DoesNotMatch(new Regex(@"switch\s*\(\s*parcel\.Method|case\s+ShippingMethod\.|parcel\.Method\s+switch"), code);
    }
}
