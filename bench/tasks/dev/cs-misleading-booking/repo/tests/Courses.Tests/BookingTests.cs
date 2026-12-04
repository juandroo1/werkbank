using Xunit;

namespace Courses.Tests;

public class BookingTests
{
    private static readonly Course Yoga = new("Y-1", "Yoga", StudioTime.At(2026, 12, 8, 12, 0), 2);

    [Fact]
    public void Studio_time_has_the_offset_of_the_season()
    {
        Assert.Equal(TimeSpan.FromHours(1), StudioTime.At(2026, 12, 8, 10, 0).Offset);
        Assert.Equal(TimeSpan.FromHours(2), StudioTime.At(2026, 7, 8, 10, 0).Offset);
    }

    [Fact]
    public void Booking_the_day_before()
    {
        var service = new BookingService(new ManualTime(StudioTime.At(2026, 12, 7, 9, 30)));
        service.AddCourse(Yoga);
        Assert.Equal("anna", service.Book("Y-1", "anna").Participant);
    }

    [Fact]
    public void Booking_closes_shortly_before_the_start()
    {
        var service = new BookingService(new ManualTime(StudioTime.At(2026, 12, 8, 10, 30)));
        service.AddCourse(Yoga);
        Assert.Throws<BookingClosedException>(() => service.Book("Y-1", "anna"));
    }

    [Fact]
    public void Full_and_duplicate_bookings()
    {
        var service = new BookingService(new ManualTime(StudioTime.At(2026, 12, 7, 9, 30)));
        service.AddCourse(Yoga);
        service.Book("Y-1", "anna");
        Assert.Throws<InvalidOperationException>(() => service.Book("Y-1", "anna"));
        service.Book("Y-1", "beat");
        Assert.Throws<BookingClosedException>(() => service.Book("Y-1", "chris"));
    }
}
