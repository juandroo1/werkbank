using Xunit;

namespace Scheduling.Tests;

public class CronExpressionTests
{
    [Fact]
    public void Every_day_at_half_past_seven()
    {
        var cron = CronExpression.Parse("30 7 * * *");
        Assert.Equal(new DateTime(2026, 6, 1, 7, 30, 0), cron.Next(new DateTime(2026, 6, 1, 7, 0, 0)));
        Assert.Equal(new DateTime(2026, 6, 2, 7, 30, 0), cron.Next(new DateTime(2026, 6, 1, 7, 30, 0)));
    }

    [Fact]
    public void Next_job()
    {
        var scheduler = new JobScheduler();
        scheduler.Add("newsletter", "0 8 * * 1");
        scheduler.Add("backup", "0 3 * * *");
        Assert.Equal(("backup", new DateTime(2026, 6, 2, 3, 0, 0)), scheduler.NextRun(new DateTime(2026, 6, 1, 12, 0, 0)));
    }

    [Fact]
    public void Four_fields_are_not_enough()
    {
        Assert.Throws<FormatException>(() => CronExpression.Parse("0 8 * *"));
    }
}
