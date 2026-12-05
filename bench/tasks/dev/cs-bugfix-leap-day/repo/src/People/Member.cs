namespace People;

public sealed record Member(string Name, DateOnly BirthDate);

/// <summary>Lists for the newsletter of the club.</summary>
public static class Birthdays
{
    /// <summary>Members with a birthday within the next <paramref name="days"/> days, soonest first, then by name.</summary>
    public static IReadOnlyList<(Member Member, DateOnly Birthday, int Turns)> Upcoming(
        IEnumerable<Member> members,
        DateOnly today,
        int days)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentOutOfRangeException.ThrowIfNegative(days);
        var last = today.AddDays(days);
        return members
            .Where(member => member.BirthDate <= today)
            .Select(member =>
            {
                var birthday = AgeCalculator.NextBirthday(member.BirthDate, today);
                return (Member: member, Birthday: birthday, Turns: AgeCalculator.AgeOn(member.BirthDate, birthday));
            })
            .Where(entry => entry.Birthday <= last)
            .OrderBy(entry => entry.Birthday)
            .ThenBy(entry => entry.Member.Name, StringComparer.Ordinal)
            .ToList();
    }
}
