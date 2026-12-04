namespace Shop;

public enum CustomerTier
{
    Standard,
    Gold,
}

public sealed record OrderLine(string Sku, int Quantity, decimal UnitPrice)
{
    public decimal Amount => Quantity * UnitPrice;
}

public sealed record Order(CustomerTier Tier, IReadOnlyList<OrderLine> Lines);
