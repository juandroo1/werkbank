namespace Rental.Pricing;

/// <summary>Prices in CHF. Started blocks of 30 minutes are charged; the first 30 minutes are free for Plus.</summary>
public sealed record Tariff(decimal Unlock, decimal PerBlock, decimal PerBlockElectric, decimal DailyCap)
{
    public static Tariff Standard { get; } = new(1.00m, 2.50m, 3.50m, 30.00m);

    public static TimeSpan Block { get; } = TimeSpan.FromMinutes(30);
}
