namespace Scheduling;

/// <summary>
/// A cron expression with five fields: minute, hour, day of month, month, day of week.
/// For now only <c>*</c> and single numbers are supported.
/// </summary>
public sealed class CronExpression
{
    private readonly int?[] _fields;

    private CronExpression(int?[] fields)
    {
        _fields = fields;
    }

    public static CronExpression Parse(string expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var parts = expression.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 5)
        {
            throw new FormatException($"A cron expression has five fields: {expression}");
        }

        return new CronExpression([.. parts.Select(part => part == "*" ? (int?)null : int.Parse(part, System.Globalization.CultureInfo.InvariantCulture))]);
    }

    /// <summary>The first time strictly after <paramref name="after"/>, at a full minute, that matches.</summary>
    public DateTime? Next(DateTime after)
    {
        var time = new DateTime(after.Year, after.Month, after.Day, after.Hour, after.Minute, 0, after.Kind).AddMinutes(1);
        var limit = after.AddYears(8);
        while (time <= limit)
        {
            if (Matches(time))
            {
                return time;
            }

            time = time.AddMinutes(1);
        }

        return null;
    }

    private bool Matches(DateTime time) =>
        (_fields[0] is null || _fields[0] == time.Minute) &&
        (_fields[1] is null || _fields[1] == time.Hour) &&
        (_fields[2] is null || _fields[2] == time.Day) &&
        (_fields[3] is null || _fields[3] == time.Month) &&
        (_fields[4] is null || _fields[4] == (int)time.DayOfWeek);
}
