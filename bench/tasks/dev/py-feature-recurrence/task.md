# Recurrence rules for the club calendar

The club calendar needs more recurrence rules than `daily` and `weekly on …`. Extend `occurrences(rule, start, end)` in
`recurrence.py`. It returns every matching date from `start` to `end` (both included) in ascending order, without
duplicates; if `end` is before `start`, the result is empty.

Rules are case-insensitive, and extra spaces around words and commas are allowed:

| Rule | Meaning |
|---|---|
| `daily` | every day |
| `workdays` | every workday (see below) |
| `weekly on <days>` | the given weekdays, e.g. `weekly on MO,TH`; codes `MO TU WE TH FR SA SU`, comma-separated |
| `every <n> weeks on <days>` | the given weekdays in every n-th week, n ≥ 1. Weeks start on Monday; the week that contains `start` is week 0 and counts, then week n, 2n, … |
| `monthly on <d>` | day d of every month, 1 ≤ d ≤ 31; in months that are shorter, the last day of the month |
| `<ordinal> <day> of month` | e.g. `second TU of month`; ordinal is `first`, `second`, `third`, `fourth` or `last` |
| `first workday of month`, `last workday of month` | the first or last workday of every month |

Any rule may end with the modifier `, shift holidays`: a date that is not a workday moves to the next workday. First the
dates from `start` to `end` are found, then they are shifted; a shifted date after `end` is dropped, and two dates that
shift to the same day count once.

A workday is Monday to Friday and not a public holiday in the canton of Bern. `calendar_ch.py` only knows the holidays of
2026; it must work for every year from 2000 to 2100. The holidays are Neujahr (1 January), Berchtoldstag (2 January),
Karfreitag (Good Friday), Ostermontag (Easter Monday), Auffahrt (Ascension, 39 days after Easter Sunday), Pfingstmontag
(Whit Monday, 50 days after Easter Sunday), Bundesfeier (1 August), Weihnachten (25 December) and Stephanstag
(26 December). Easter Sunday follows the Gregorian calendar.

Anything else is invalid and raises `ValueError`: an unknown rule, an unknown weekday code, an empty list of days,
n < 1, d outside 1–31, an unknown ordinal or an unknown modifier.

Keep the interfaces `occurrences(rule: str, start: date, end: date) -> list[date]`, `is_workday(day: date) -> bool` and
`is_holiday(day: date) -> bool`. The existing tests in `tests/` must keep passing.
