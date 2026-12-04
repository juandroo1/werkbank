namespace People;

/// <summary>Ages and birthdays of members.</summary>
public static class AgeCalculator
{
    /// <summary>The age in completed years on <paramref name="date"/>.</summary>
    public static int AgeOn(DateOnly birthDate, DateOnly date)
    {
        if (date < birthDate)
        {
            throw new ArgumentOutOfRangeException(nameof(date), "The date is before the birth date.");
        }

        var age = date.Year - birthDate.Year;
        if (date.DayOfYear < birthDate.DayOfYear)
        {
            age--;
        }

        return age;
    }

    /// <summary>The next birthday on or after <paramref name="from"/>.</summary>
    public static DateOnly NextBirthday(DateOnly birthDate, DateOnly from)
    {
        if (from < birthDate)
        {
            throw new ArgumentOutOfRangeException(nameof(from), "The date is before the birth date.");
        }

        var birthday = new DateOnly(from.Year, birthDate.Month, birthDate.Day);
        return birthday >= from ? birthday : birthday.AddYears(1);
    }
}
