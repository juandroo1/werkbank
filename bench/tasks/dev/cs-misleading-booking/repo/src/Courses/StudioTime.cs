namespace Courses;

/// <summary>Local time of the studio in Bern.</summary>
public static class StudioTime
{
    private static readonly TimeZoneInfo Bern = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>A local date and time in Bern, with the offset that applies then (+01:00 or +02:00).</summary>
    public static DateTimeOffset At(int year, int month, int day, int hour, int minute)
    {
        var local = new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, Bern.GetUtcOffset(local));
    }
}
