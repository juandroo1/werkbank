using People;
using Xunit;

namespace People.Tests;

public class AgeCalculatorTests
{
    [Theory]
    [InlineData("1990-06-15", "2026-06-14", 35)]
    [InlineData("1990-06-15", "2026-06-15", 36)]
    [InlineData("1990-01-01", "2026-12-31", 36)]
    [InlineData("2026-03-10", "2026-03-10", 0)]
    public void Age(string birth, string date, int age)
    {
        Assert.Equal(age, AgeCalculator.AgeOn(DateOnly.Parse(birth), DateOnly.Parse(date)));
    }

    [Fact]
    public void Age_before_birth_throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AgeCalculator.AgeOn(new DateOnly(2000, 5, 1), new DateOnly(1999, 5, 1)));
    }

    [Fact]
    public void Next_birthday_later_this_year_and_next_year()
    {
        var birth = new DateOnly(1985, 8, 20);
        Assert.Equal(new DateOnly(2026, 8, 20), AgeCalculator.NextBirthday(birth, new DateOnly(2026, 3, 1)));
        Assert.Equal(new DateOnly(2026, 8, 20), AgeCalculator.NextBirthday(birth, new DateOnly(2026, 8, 20)));
        Assert.Equal(new DateOnly(2027, 8, 20), AgeCalculator.NextBirthday(birth, new DateOnly(2026, 8, 21)));
    }

    [Fact]
    public void Upcoming_birthdays()
    {
        var members = new[]
        {
            new Member("Vreni", new DateOnly(1970, 12, 10)),
            new Member("Ueli", new DateOnly(1988, 12, 6)),
            new Member("Ruth", new DateOnly(1955, 1, 2)),
        };
        var upcoming = Birthdays.Upcoming(members, new DateOnly(2026, 12, 4), 30);
        Assert.Equal(["Ueli", "Vreni", "Ruth"], upcoming.Select(entry => entry.Member.Name));
        Assert.Equal(38, upcoming[0].Turns);
        Assert.Equal(new DateOnly(2027, 1, 2), upcoming[2].Birthday);
    }
}
