# Birthdays on 29 February

The member administration crashes for members born on 29 February when it lists the next birthdays, and their age
is sometimes wrong. Fix `AgeCalculator` in `src/People`.

Rules:

- In a common year, a birthday on 29 February is celebrated on 28 February. In leap years it is on 29 February.
- `AgeOn(birthDate, date)` is the age in completed years on `date`: it goes up by one on the birthday. A `date`
  before `birthDate` throws an `ArgumentOutOfRangeException`.
- `NextBirthday(birthDate, from)` is the date of the next birthday on or after `from` (on `from` itself if it is the
  birthday). A `from` before `birthDate` throws an `ArgumentOutOfRangeException`.

Keep the public interface. Tests run with `dotnet test`.
