using Xunit;

namespace Scheduling.Tests;

public class CronDialectTests
{
    private static DateTime At(int year, int month, int day, int hour = 0, int minute = 0) => new(year, month, day, hour, minute, 0);

    [Theory]
    [InlineData("0 9 L * *", "2026-01-31 09:00", "2026-02-28 09:00")]
    [InlineData("0 9 L * *", "2028-02-01 00:00", "2028-02-29 09:00")]
    [InlineData("0 9 1,15,L * *", "2026-04-15 09:00", "2026-04-30 09:00")]
    [InlineData("0 9 L 2 *", "2026-03-01 00:00", "2027-02-28 09:00")]
    [InlineData("0 9 * * FRI#2", "2026-06-12 09:00", "2026-07-10 09:00")]
    [InlineData("0 9 * * fri#2", "2026-06-01 00:00", "2026-06-12 09:00")]
    [InlineData("0 9 * * 1#5", "2026-01-01 00:00", "2026-03-30 09:00")]
    [InlineData("0 9 * * 5L", "2026-06-26 09:00", "2026-07-31 09:00")]
    [InlineData("0 9 * * FRIL", "2026-06-26 09:00", "2026-07-31 09:00")]
    [InlineData("0 9 * * 0L", "2026-02-01 00:00", "2026-02-22 09:00")]
    [InlineData("0 9 * * 7L", "2026-02-01 00:00", "2026-02-22 09:00")]
    [InlineData("0 9 * * 7#1", "2026-06-01 00:00", "2026-06-07 09:00")]
    [InlineData("0 9 * * MON#1,FRIL", "2026-06-02 00:00", "2026-06-26 09:00")]
    [InlineData("0 9 * * MON#1,FRIL", "2026-06-27 00:00", "2026-07-06 09:00")]
    [InlineData("0 9 * * MON#1,3", "2026-06-02 00:00", "2026-06-03 09:00")]
    public void Dialect_items(string expression, string after, string expected)
    {
        var start = DateTime.ParseExact(after, "yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        var next = CronExpression.Parse(expression).Next(start);
        Assert.Equal(DateTime.ParseExact(expected, "yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture), next);
    }

    [Fact]
    public void Dialect_items_restrict_their_field()
    {
        Assert.Equal(At(2026, 6, 13, 9), CronExpression.Parse("0 9 L * SAT").Next(At(2026, 6, 7)));
        Assert.Equal(At(2026, 6, 12, 9), CronExpression.Parse("0 9 13 * FRI#2").Next(At(2026, 6, 1)));
        Assert.Equal(At(2026, 6, 13, 9), CronExpression.Parse("0 9 13 * FRI#2").Next(At(2026, 6, 12, 9)));
        Assert.Equal(At(2026, 6, 30, 9), CronExpression.Parse("0 9 L * *").Next(At(2026, 6, 13, 9)));
        Assert.Equal(At(2026, 6, 26, 9), CronExpression.Parse("0 9 * * 5L").Next(At(2026, 6, 1)));
    }

    [Fact]
    public void A_fifth_weekday_that_never_comes()
    {
        Assert.Null(CronExpression.Parse("0 9 * 2 THU#5").Next(At(2026, 1, 1)));
    }

    [Theory]
    [InlineData("L * * * *")]
    [InlineData("0 L * * *")]
    [InlineData("0 0 * L *")]
    [InlineData("0 0 * * L")]
    [InlineData("0 0 L-3 * *")]
    [InlineData("0 0 1-L * *")]
    [InlineData("0 0 L/2 * *")]
    [InlineData("0 0 #2 * *")]
    [InlineData("0 0 5#2 * *")]
    [InlineData("0 0 * * FRI#0")]
    [InlineData("0 0 * * FRI#6")]
    [InlineData("0 0 * * #2")]
    [InlineData("0 0 * * FRI#")]
    [InlineData("0 0 * * MON-FRI#2")]
    [InlineData("0 0 * * 1#2#3")]
    [InlineData("0 0 * * 8L")]
    [InlineData("0 0 * * MON-FRIL")]
    [InlineData("0 0 * * */2L")]
    [InlineData("0 0 * * 5L/2")]
    [InlineData("0 0 * * FRI#2/2")]
    public void Invalid_dialect_items(string expression)
    {
        Assert.Throws<FormatException>(() => CronExpression.Parse(expression));
    }
}
