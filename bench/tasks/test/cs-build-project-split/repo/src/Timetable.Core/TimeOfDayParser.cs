using System.Globalization;

namespace Timetable.Core;

/// <summary>Reads "HH:mm" times as the timetable feed writes them.</summary>
internal static class TimeOfDayParser
{
    public static TimeOnly Parse(string text)
    {
        return TimeOnly.TryParseExact(text.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : throw new FormatException($"not a time: {text}");
    }
}
