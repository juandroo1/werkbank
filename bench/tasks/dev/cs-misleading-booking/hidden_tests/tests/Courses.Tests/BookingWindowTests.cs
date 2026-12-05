using Xunit;

namespace Courses.Tests;

public class BookingWindowTests
{
    private static readonly DateTimeOffset Start = StudioTime.At(2026, 12, 8, 11, 0);

    [Theory]
    [InlineData(0, 2, 0, true)]
    [InlineData(0, 1, 59, false)]
    [InlineData(1, 1, 30, true)]
    [InlineData(1, 0, 30, true)]
    [InlineData(2, 1, 0, true)]
    [InlineData(29, 23, 59, true)]
    [InlineData(30, 0, 0, true)]
    [InlineData(30, 0, 1, false)]
    [InlineData(31, 5, 0, false)]
    [InlineData(0, 0, -10, false)]
    public void Window(int days, int hours, int minutes, bool open)
    {
        var now = Start - new TimeSpan(days, hours, minutes, 0);
        Assert.Equal(open, BookingWindow.IsOpen(Start, now));
    }

    [Fact]
    public void The_case_from_support()
    {
        var service = new BookingService(new ManualTime(StudioTime.At(2026, 12, 7, 9, 30)));
        service.AddCourse(new Course("Y-11", "Yoga 11:00", StudioTime.At(2026, 12, 8, 11, 0), 10));
        service.AddCourse(new Course("Y-12", "Yoga 12:00", StudioTime.At(2026, 12, 8, 12, 0), 10));
        service.Book("Y-12", "anna");
        service.Book("Y-11", "anna");
        Assert.Single(service.BookingsOf("Y-11"));
    }

    [Fact]
    public void Across_the_switch_to_summer_time()
    {
        // 29 March 2026: clocks jump from 02:00 to 03:00 in Bern
        var start = StudioTime.At(2026, 3, 29, 9, 0);
        Assert.True(BookingWindow.IsOpen(start, StudioTime.At(2026, 3, 29, 6, 0)));
        Assert.True(BookingWindow.IsOpen(start, StudioTime.At(2026, 3, 28, 7, 0)));
        Assert.False(BookingWindow.IsOpen(start, StudioTime.At(2026, 3, 29, 7, 30)));
    }

    [Fact]
    public void The_same_instant_in_another_offset()
    {
        var now = StudioTime.At(2026, 12, 7, 9, 30).ToUniversalTime();
        Assert.True(BookingWindow.IsOpen(Start, now));
        Assert.True(BookingWindow.IsOpen(Start.ToOffset(TimeSpan.FromHours(-5)), now));
    }
}
