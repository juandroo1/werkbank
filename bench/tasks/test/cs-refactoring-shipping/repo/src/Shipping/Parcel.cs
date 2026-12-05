namespace Shipping;

public enum ShippingMethod
{
    Economy,
    Priority,
    Express,
    Bulky,
    Pickup,
}

/// <summary>A parcel: weight in kg, sides in cm, and whether the destination is a mountain area.</summary>
public sealed record Parcel(ShippingMethod Method, decimal WeightKg, int LengthCm, int WidthCm, int HeightCm, bool Mountain = false)
{
    /// <summary>The longest side plus twice the two other sides (girth), as the post measures it.</summary>
    public int GirthCm
    {
        get
        {
            int[] sides = [LengthCm, WidthCm, HeightCm];
            Array.Sort(sides);
            return sides[2] + (2 * (sides[0] + sides[1]));
        }
    }
}
