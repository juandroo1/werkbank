using Rental.Model;

namespace Rental.Pricing;

public sealed class PriceCalculator
{
    private readonly Tariff _tariff;

    public PriceCalculator(Tariff tariff)
    {
        _tariff = tariff;
    }

    public PriceCalculator()
        : this(Tariff.Standard)
    {
    }

    /// <summary>The price of a rental of <paramref name="duration"/>, rounded to 5 Rappen.</summary>
    public decimal Price(TimeSpan duration, bool electric, Tier tier)
    {
        if (duration < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(duration));
        }

        var blocks = (int)Math.Ceiling(duration / Tariff.Block);
        if (tier == Tier.Plus)
        {
            blocks = Math.Max(0, blocks - 1);
        }

        var perBlock = electric ? _tariff.PerBlockElectric : _tariff.PerBlock;
        var days = Math.Max(1, (int)Math.Ceiling(duration.TotalDays));
        var price = Math.Min(_tariff.Unlock + (blocks * perBlock), _tariff.DailyCap * days);
        return Math.Round(price * 20, MidpointRounding.AwayFromZero) / 20;
    }
}
