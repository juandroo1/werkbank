namespace Shipping;

/// <summary>Shipping costs in CHF.</summary>
public sealed class ShippingCost
{
    public decimal Calculate(Parcel parcel)
    {
        ArgumentNullException.ThrowIfNull(parcel);
        if (parcel.WeightKg <= 0 || parcel.LengthCm <= 0 || parcel.WidthCm <= 0 || parcel.HeightCm <= 0)
        {
            throw new ArgumentException("weight and sides must be positive", nameof(parcel));
        }

        decimal cost;
        switch (parcel.Method)
        {
            case ShippingMethod.Economy:
                if (parcel.WeightKg > 30)
                {
                    throw new ArgumentException("economy parcels weigh at most 30 kg", nameof(parcel));
                }

                cost = parcel.WeightKg <= 2 ? 7.00m : parcel.WeightKg <= 10 ? 9.70m : 20.50m;
                if (parcel.GirthCm > 300)
                {
                    throw new ArgumentException("economy parcels have a girth of at most 300 cm", nameof(parcel));
                }

                break;

            case ShippingMethod.Priority:
                if (parcel.WeightKg > 30)
                {
                    throw new ArgumentException("priority parcels weigh at most 30 kg", nameof(parcel));
                }

                cost = parcel.WeightKg <= 2 ? 9.00m : parcel.WeightKg <= 10 ? 10.70m : 23.00m;
                if (parcel.Mountain)
                {
                    cost += 2.00m;
                }

                break;

            case ShippingMethod.Express:
                cost = 25.00m + (Math.Ceiling(parcel.WeightKg) * 1.50m);
                if (parcel.Mountain)
                {
                    cost *= 1.2m;
                }

                break;

            case ShippingMethod.Bulky:
                cost = 30.00m;
                if (parcel.GirthCm > 300)
                {
                    cost += (parcel.GirthCm - 300) * 0.10m;
                }

                cost += Math.Max(0, parcel.WeightKg - 10) * 0.80m;
                break;

            case ShippingMethod.Pickup:
                cost = parcel.WeightKg <= 30 ? 0m : 5.00m;
                break;

            default:
                throw new NotSupportedException($"unknown shipping method {parcel.Method}");
        }

        return Math.Round(cost * 20, MidpointRounding.AwayFromZero) / 20;
    }
}
