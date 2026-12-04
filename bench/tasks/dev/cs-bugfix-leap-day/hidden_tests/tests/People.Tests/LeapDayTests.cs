using People;
using Xunit;

namespace People.Tests;

public class LeapDayTests
{
    private static readonly DateOnly LeapBaby = new(2000, 2, 29);

    [Theory]
    [InlineData("2026-02-27", 25)]
    [InlineData("2026-02-28", 26)]
    [InlineData("2026-03-01", 26)]
    [InlineData("2028-02-28", 27)]
    [InlineData("2028-02-29", 28)]
    [InlineData("2001-02-28", 1)]
    [InlineData("2000-02-29", 0)]
    public void Age_of_a_leap_day_baby(string date, int age)
    {
        Assert.Equal(age, AgeCalculator.AgeOn(LeapBaby, DateOnly.Parse(date)));
    }

    [Theory]
    [InlineData("2026-01-10", "2026-02-28")]
    [InlineData("2026-02-28", "2026-02-28")]
    [InlineData("2026-03-01", "2027-02-28")]
    [InlineData("2027-03-01", "2028-02-29")]
    [InlineData("2028-02-29", "2028-02-29")]
    [InlineData("2099-12-31", "2100-02-28")]
    public void Next_birthday_of_a_leap_day_baby(string from, string birthday)
    {
        Assert.Equal(DateOnly.Parse(birthday), AgeCalculator.NextBirthday(LeapBaby, DateOnly.Parse(from)));
    }

    [Theory]
    [InlineData("1990-03-01", "2028-02-29", 37)]
    [InlineData("1990-03-01", "2028-03-01", 38)]
    [InlineData("1991-12-31", "2028-12-30", 36)]
    [InlineData("1992-03-01", "2027-03-01", 35)]
    [InlineData("1992-12-31", "2027-12-31", 35)]
    [InlineData("1992-02-28", "2027-02-28", 35)]
    public void Age_around_leap_years_for_other_birthdays(string birth, string date, int age)
    {
        Assert.Equal(age, AgeCalculator.AgeOn(DateOnly.Parse(birth), DateOnly.Parse(date)));
    }

    [Fact]
    public void Next_birthday_before_birth_throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AgeCalculator.NextBirthday(LeapBaby, new DateOnly(2000, 2, 28)));
    }

    [Fact]
    public void Upcoming_birthdays_include_leap_day_babies()
    {
        var members = new[] { new Member("Hanspeter", LeapBaby), new Member("Anna", new DateOnly(1999, 3, 1)) };
        var upcoming = Birthdays.Upcoming(members, new DateOnly(2027, 2, 20), 14);
        Assert.Equal(["Hanspeter", "Anna"], upcoming.Select(entry => entry.Member.Name));
        Assert.Equal(new DateOnly(2027, 2, 28), upcoming[0].Birthday);
        Assert.Equal(27, upcoming[0].Turns);
        Assert.Equal(28, upcoming[1].Turns);
    }
}
