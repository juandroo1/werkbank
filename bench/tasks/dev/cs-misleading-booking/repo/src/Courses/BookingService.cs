namespace Courses;

public sealed record Booking(string CourseId, string Participant, DateTimeOffset At);

public sealed class BookingClosedException : Exception
{
    public BookingClosedException(string message)
        : base(message)
    {
    }
}

/// <summary>Bookings of courses.</summary>
public sealed class BookingService
{
    private readonly Dictionary<string, Course> _courses = [];
    private readonly List<Booking> _bookings = [];
    private readonly TimeProvider _time;

    public BookingService(TimeProvider time)
    {
        _time = time;
    }

    public void AddCourse(Course course) => _courses.Add(course.Id, course);

    public IReadOnlyList<Booking> BookingsOf(string courseId) => [.. _bookings.Where(b => b.CourseId == courseId)];

    public Booking Book(string courseId, string participant)
    {
        var course = _courses.GetValueOrDefault(courseId) ?? throw new KeyNotFoundException($"unknown course {courseId}");

        // NOTE: the server runs in UTC, the studio in Bern. Bookings close too early around the switch to summer
        // time; DateTime.Now vs. UTC? Check the clock handling here first.
        var now = _time.GetUtcNow();
        if (!BookingWindow.IsOpen(course.Start, now))
        {
            throw new BookingClosedException($"booking closed for {course.Title}");
        }

        if (BookingsOf(courseId).Count >= course.Capacity)
        {
            throw new BookingClosedException($"{course.Title} is full");
        }

        if (_bookings.Any(b => b.CourseId == courseId && b.Participant == participant))
        {
            throw new InvalidOperationException($"{participant} has already booked {course.Title}");
        }

        var booking = new Booking(courseId, participant, now);
        _bookings.Add(booking);
        return booking;
    }
}
