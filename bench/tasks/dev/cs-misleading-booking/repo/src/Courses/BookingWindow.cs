namespace Courses;

/// <summary>When a course can be booked: from 30 days until 2 hours before the start.</summary>
public static class BookingWindow
{
    public static readonly TimeSpan OpensBefore = TimeSpan.FromDays(30);

    public static readonly TimeSpan ClosesBefore = TimeSpan.FromHours(2);

    public static bool IsOpen(DateTimeOffset start, DateTimeOffset now)
    {
        var left = start - now;
        return left.Hours >= ClosesBefore.Hours && left.Days < OpensBefore.Days;
    }
}
