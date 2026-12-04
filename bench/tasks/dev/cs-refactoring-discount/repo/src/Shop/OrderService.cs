namespace Shop;

/// <summary>Prices an order. The discounts apply one after the other, each on the amount left by the previous one.</summary>
public sealed class OrderService
{
    public decimal CalculateTotal(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);

        var amount = order.Lines.Sum(line => line.Amount);

        // Bulk: 5 % off every line with at least 10 pieces.
        var bulk = 0m;
        foreach (var line in order.Lines)
        {
            if (line.Quantity >= 10)
            {
                bulk += line.Amount * 0.05m;
            }
        }

        amount -= bulk;

        // Volume: 10 % off orders of CHF 200 or more, after the bulk discount.
        if (amount >= 200m)
        {
            amount -= amount * 0.10m;
        }

        // Loyalty: Gold customers get another 3 %.
        if (order.Tier == CustomerTier.Gold)
        {
            amount -= amount * 0.03m;
        }

        return Math.Round(amount, 2, MidpointRounding.AwayFromZero);
    }
}
