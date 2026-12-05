using System.Globalization;
using Xunit;

namespace Scheduling.Tests;

public class CronSyntaxTests
{
    private static DateTime At(string text) => DateTime.ParseExact(text, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("*/15 * * * *", "2026-06-01 10:07:30", "2026-06-01 10:15:00")]
    [InlineData("*/15 * * * *", "2026-06-01 10:45:00", "2026-06-01 11:00:00")]
    [InlineData("5/20 * * * *", "2026-06-01 10:46:00", "2026-06-01 11:05:00")]
    [InlineData("0 8-18/5 * * *", "2026-06-01 13:00:00", "2026-06-01 18:00:00")]
    [InlineData("0 8-18/5 * * *", "2026-06-01 18:00:00", "2026-06-02 08:00:00")]
    [InlineData("0,30 9,17 * * *", "2026-06-01 09:30:00", "2026-06-01 17:00:00")]
    [InlineData("10-12,40 * * * *", "2026-06-01 10:12:00", "2026-06-01 10:40:00")]
    [InlineData("0 9 * * MON-FRI", "2026-06-05 10:00:00", "2026-06-08 09:00:00")]
    [InlineData("0 9 * * mon-fri", "2026-06-06 08:00:00", "2026-06-08 09:00:00")]
    [InlineData("0 12 1 jan,Jul *", "2026-06-01 00:00:00", "2026-07-01 12:00:00")]
    [InlineData("0 12 1 JAN,JUL *", "2026-07-01 12:00:00", "2027-01-01 12:00:00")]
    [InlineData("0 10 * * 7", "2026-06-01 00:00:00", "2026-06-07 10:00:00")]
    [InlineData("0 10 * * 0", "2026-06-01 00:00:00", "2026-06-07 10:00:00")]
    [InlineData("0 10 * * SUN", "2026-06-01 00:00:00", "2026-06-07 10:00:00")]
    [InlineData("0 0 29 2 *", "2026-03-01 00:00:00", "2028-02-29 00:00:00")]
    [InlineData("59 23 31 12 *", "2026-12-31 23:59:00", "2027-12-31 23:59:00")]
    [InlineData("  0   12  *  *  * ", "2026-06-01 12:00:00", "2026-06-02 12:00:00")]
    [InlineData("* * * * *", "2026-06-01 10:00:59", "2026-06-01 10:01:00")]
    [InlineData("0 0 1 */3 *", "2026-06-01 00:00:00", "2026-07-01 00:00:00")]
    [InlineData("30 6 * 11-12 1-5", "2026-06-01 00:00:00", "2026-11-02 06:30:00")]
    public void Next_time(string expression, string after, string expected)
    {
        Assert.Equal(At(expected), CronExpression.Parse(expression).Next(At(after)));
    }

    [Theory]
    [InlineData("@hourly", "2026-06-01 11:00:00")]
    [InlineData("@daily", "2026-06-02 00:00:00")]
    [InlineData("@weekly", "2026-06-07 00:00:00")]
    [InlineData("@monthly", "2026-07-01 00:00:00")]
    [InlineData("@yearly", "2027-01-01 00:00:00")]
    public void Shortcuts(string expression, string expected)
    {
        Assert.Equal(At(expected), CronExpression.Parse(expression).Next(At("2026-06-01 10:20:00")));
    }

    [Fact]
    public void Day_of_month_or_day_of_week_when_both_are_restricted()
    {
        var cron = CronExpression.Parse("0 0 13 * 5");
        Assert.Equal(At("2026-06-05 00:00:00"), cron.Next(At("2026-06-01 00:00:00")));
        Assert.Equal(At("2026-06-12 00:00:00"), cron.Next(At("2026-06-05 00:00:00")));
        Assert.Equal(At("2026-06-13 00:00:00"), cron.Next(At("2026-06-12 00:00:00")));

        var firstWeek = CronExpression.Parse("0 0 1-7 * MON");
        Assert.Equal(At("2026-06-02 00:00:00"), firstWeek.Next(At("2026-06-01 00:00:00")));
        Assert.Equal(At("2026-06-15 00:00:00"), firstWeek.Next(At("2026-06-08 00:00:00")));
    }

    [Fact]
    public void Day_of_month_and_day_of_week_when_one_is_a_star()
    {
        Assert.Equal(At("2026-06-13 00:00:00"), CronExpression.Parse("0 0 13 * *").Next(At("2026-06-01 00:00:00")));
        Assert.Equal(At("2026-06-05 00:00:00"), CronExpression.Parse("0 0 * * 5").Next(At("2026-06-01 00:00:00")));
        Assert.Equal(At("2026-06-02 00:00:00"), CronExpression.Parse("0 0 */1 * 5").Next(At("2026-06-01 00:00:00")));
    }

    [Fact]
    public void Keeps_the_kind()
    {
        var after = new DateTime(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc);
        var next = CronExpression.Parse("0 * * * *").Next(after);
        Assert.Equal(DateTimeKind.Utc, next!.Value.Kind);
        Assert.Equal(new DateTime(2026, 6, 1, 11, 0, 0, DateTimeKind.Utc), next);
    }

    [Theory]
    [InlineData("0 0 30 2 *")]
    [InlineData("0 0 31 4,6,9,11 *")]
    public void Never(string expression)
    {
        Assert.Null(CronExpression.Parse(expression).Next(At("2026-06-01 00:00:00")));
    }

    [Theory]
    [InlineData("60 * * * *")]
    [InlineData("* 24 * * *")]
    [InlineData("* * 0 * *")]
    [InlineData("* * 32 * *")]
    [InlineData("* * * 0 *")]
    [InlineData("* * * 13 *")]
    [InlineData("* * * * 8")]
    [InlineData("5-3 * * * *")]
    [InlineData("*/0 * * * *")]
    [InlineData("1,,2 * * * *")]
    [InlineData("1, * * * *")]
    [InlineData("* * * FOO *")]
    [InlineData("* * * * MO")]
    [InlineData("* * * JAN *x")]
    [InlineData("a * * * *")]
    [InlineData("-1 * * * *")]
    [InlineData("1-2-3 * * * *")]
    [InlineData("*/ * * * *")]
    [InlineData("1/2/3 * * * *")]
    [InlineData("* * * * * *")]
    [InlineData("@reboot")]
    [InlineData("")]
    public void Invalid(string expression)
    {
        Assert.Throws<FormatException>(() => CronExpression.Parse(expression));
    }

    [Fact]
    public void Scheduler_with_the_full_syntax()
    {
        var scheduler = new JobScheduler();
        scheduler.Add("reservations", "*/30 7-21 * * MON-FRI");
        scheduler.Add("invoices", "0 6 1 * *");
        scheduler.Add("newsletter", "@weekly");
        Assert.Equal(("newsletter", At("2026-06-07 00:00:00")), scheduler.NextRun(At("2026-06-05 21:30:00")));
        Assert.Equal(("invoices", At("2026-07-01 06:00:00")), scheduler.NextRun(At("2026-06-30 21:45:00")));
        Assert.Equal(("reservations", At("2026-07-01 07:00:00")), scheduler.NextRun(At("2026-07-01 06:00:00")));
    }
}
