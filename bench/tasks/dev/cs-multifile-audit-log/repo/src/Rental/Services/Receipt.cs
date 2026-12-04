using System.Globalization;
using System.Text;

using Rental.Model;

namespace Rental.Services;

/// <summary>The text of the receipt that customers get by e-mail.</summary>
public static class Receipt
{
    private static readonly TimeZoneInfo Bern = FindBern();

    public static string Text(RentalRecord rental, Bike bike, Station station)
    {
        var start = TimeZoneInfo.ConvertTime(rental.Start, Bern);
        var end = TimeZoneInfo.ConvertTime(rental.End ?? rental.Start, Bern);
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Rental {rental.Id}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Bike {bike.Id} ({bike.Model}{(bike.Electric ? ", electric" : "")})");
        text.AppendLine(CultureInfo.InvariantCulture, $"From {start:dd.MM.yyyy HH:mm} at {rental.FromStationId}");
        text.AppendLine(CultureInfo.InvariantCulture, $"To   {end:dd.MM.yyyy HH:mm} at {station.Name}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Price CHF {RentalService.FormatPrice(rental.Price ?? 0m)}");
        return text.ToString();
    }

    private static TimeZoneInfo FindBern()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
    }
}
