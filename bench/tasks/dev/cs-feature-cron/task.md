# Full cron syntax for the job scheduler

`CronExpression` (`src/Scheduling/CronExpression.cs`) only understands `*` and single numbers. The club's jobs need the
usual cron syntax. Extend `CronExpression.Parse` and `CronExpression.Next`; keep their signatures.

An expression has five fields separated by spaces (more than one space is fine): minute (0–59), hour (0–23), day of
month (1–31), month (1–12) and day of week (0–7, where 0 and 7 are both Sunday). Each field is a comma-separated list
of items; an item is one of:

| Item | Meaning |
|---|---|
| `*` | every value |
| `n` | the value n |
| `a-b` | a to b, both included; a must not be greater than b |
| `*/s`, `a-b/s` | every s-th value, starting at the first value of the range (`*/15` in the minute field is 0, 15, 30, 45) |
| `a/s` | every s-th value from a up to the maximum of the field |

Months may also be written `JAN`–`DEC` and days of the week `SUN`–`SAT`, in any case, also in ranges (`MON-FRI`).
Instead of five fields the expression may be one of `@yearly` (`0 0 1 1 *`), `@monthly` (`0 0 1 * *`), `@weekly`
(`0 0 * * 0`), `@daily` (`0 0 * * *`) or `@hourly` (`0 * * * *`).

The club's monthly jobs also need three items from other cron dialects:

| Item | Field | Meaning |
|---|---|---|
| `L` | day of month | the last day of the month |
| `d#k` | day of week | the k-th weekday d of the month, k from 1 to 5 (`FRI#2` is the second Friday); a month without it does not match |
| `dL` | day of week | the last weekday d of the month (`5L` or `FRIL`) |

They are list items like the others (`1,15,L`, `MON#1,FRIL`), but cannot be part of a range or have a step. In any other
field, or with a range or a step, they are invalid.

Day of month and day of week work as in classic cron: if both fields are restricted (neither is exactly `*`), a day
matches if it matches **either** of them; otherwise both must match.

`Next(after)` returns the first time strictly after `after`, at a full minute (seconds 0), that matches. If there is
none within the next 8 years, it returns `null`. Times have no time zone; keep the `Kind` of `after`.

Anything invalid throws a `FormatException`: a wrong number of fields, a value outside its field's range, a range
with a > b, a step of 0, an empty list item, an unknown name or any other text.

`JobScheduler` uses `CronExpression` and must keep working. The tests in `tests/` must keep passing.
