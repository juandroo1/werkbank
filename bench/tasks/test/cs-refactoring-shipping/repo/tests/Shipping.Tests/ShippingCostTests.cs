using Xunit;

namespace Shipping.Tests;

public class ShippingCostTests
{
    private readonly ShippingCost _shipping = new();

    [Theory]
    [InlineData(ShippingMethod.Economy, 1.5, false, 7.00)]
    [InlineData(ShippingMethod.Economy, 8, false, 9.70)]
    [InlineData(ShippingMethod.Economy, 25, true, 20.50)]
    [InlineData(ShippingMethod.Priority, 2, false, 9.00)]
    [InlineData(ShippingMethod.Priority, 12, true, 25.00)]
    [InlineData(ShippingMethod.Express, 3.2, false, 31.00)]
    [InlineData(ShippingMethod.Express, 3.2, true, 37.20)]
    [InlineData(ShippingMethod.Pickup, 31, false, 5.00)]
    [InlineData(ShippingMethod.Pickup, 3, false, 0.00)]
    public void Small_parcels(ShippingMethod method, double weight, bool mountain, double cost)
    {
        Assert.Equal((decimal)cost, _shipping.Calculate(new Parcel(method, (decimal)weight, 40, 30, 20, mountain)));
    }

    [Fact]
    public void Bulky_by_girth_and_weight()
    {
        Assert.Equal(37.60m, _shipping.Calculate(new Parcel(ShippingMethod.Bulky, 14.5m, 200, 40, 30)));
        Assert.Equal(30.00m, _shipping.Calculate(new Parcel(ShippingMethod.Bulky, 4m, 100, 40, 30)));
    }

    [Fact]
    public void Limits()
    {
        Assert.Throws<ArgumentException>(() => _shipping.Calculate(new Parcel(ShippingMethod.Economy, 31m, 40, 30, 20)));
        Assert.Throws<ArgumentException>(() => _shipping.Calculate(new Parcel(ShippingMethod.Economy, 3m, 200, 40, 30)));
        Assert.Throws<ArgumentException>(() => _shipping.Calculate(new Parcel(ShippingMethod.Priority, 30.5m, 40, 30, 20)));
        Assert.Throws<ArgumentException>(() => _shipping.Calculate(new Parcel(ShippingMethod.Express, 0m, 40, 30, 20)));
        Assert.Throws<NotSupportedException>(() => _shipping.Calculate(new Parcel((ShippingMethod)99, 1m, 40, 30, 20)));
    }
}
