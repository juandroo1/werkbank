namespace Scheduling;

/// <summary>Runs the club's jobs (newsletter, court reservations, invoices) on their cron schedules.</summary>
public sealed class JobScheduler
{
    private readonly List<(string Name, CronExpression Schedule)> _jobs = [];

    public void Add(string name, string cron) => _jobs.Add((name, CronExpression.Parse(cron)));

    /// <summary>The next job run after <paramref name="after"/>; jobs at the same time in the order they were added.</summary>
    public (string Name, DateTime Time)? NextRun(DateTime after)
    {
        (string Name, DateTime Time)? next = null;
        foreach (var (name, schedule) in _jobs)
        {
            if (schedule.Next(after) is { } time && (next is null || time < next.Value.Time))
            {
                next = (name, time);
            }
        }

        return next;
    }
}
