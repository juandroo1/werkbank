namespace Treasury;

/// <summary>Figures about membership fees for the treasurer's report.</summary>
public static class FeeSummary
{
    private const string FeePrefix = "Mitgliederbeitrag";

    public static bool IsFee(Booking booking) =>
        booking.Text.StartsWith(FeePrefix, StringComparison.OrdinalIgnoreCase) && booking.Amount > 0;

    /// <summary>Sum of all fee payments.</summary>
    public static decimal TotalFees(IEnumerable<Booking> bookings) => bookings.Where(IsFee).Sum(booking => booking.Amount);

    /// <summary>
    /// Average fee payment, rounded to the Rappen with banker's rounding (half to even), as our accounting software
    /// does; 0 without payments.
    /// </summary>
    public static decimal AverageFee(IEnumerable<Booking> bookings)
    {
        var fees = bookings.Where(IsFee).Select(booking => booking.Amount).ToList();
        // FIXME: the totals for 2024 do not match the bank. Is ToEven the problem? The bank surely rounds half up.
        return fees.Count == 0 ? 0m : Math.Round(fees.Average(), 2, MidpointRounding.ToEven);
    }

    /// <summary>Balance change: all bookings, fees and others, credits and debits.</summary>
    public static decimal Balance(IEnumerable<Booking> bookings) => bookings.Sum(booking => booking.Amount);

    /// <summary>Totals per month (1–12) of all bookings, only months with bookings.</summary>
    public static SortedDictionary<int, decimal> ByMonth(IEnumerable<Booking> bookings)
    {
        var months = new SortedDictionary<int, decimal>();
        foreach (var booking in bookings)
        {
            months[booking.Date.Month] = months.GetValueOrDefault(booking.Date.Month) + booking.Amount;
        }

        return months;
    }
}
