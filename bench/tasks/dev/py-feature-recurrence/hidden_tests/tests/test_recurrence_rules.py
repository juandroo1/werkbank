from datetime import date

import pytest

from calendar_ch import is_holiday, is_workday
from recurrence import occurrences


@pytest.mark.parametrize(
    "day",
    [
        date(2000, 4, 21),  # Karfreitag
        date(2024, 3, 29),  # Karfreitag
        date(2025, 4, 21),  # Ostermontag
        date(2027, 5, 6),  # Auffahrt
        date(2028, 6, 5),  # Pfingstmontag
        date(2100, 3, 29),  # Ostermontag
        date(2031, 1, 2),  # Berchtoldstag
        date(2045, 12, 26),  # Stephanstag
    ],
)
def test_holidays_in_other_years(day):
    assert is_holiday(day)
    assert not is_workday(day)


@pytest.mark.parametrize("day", [date(2024, 4, 5), date(2027, 4, 3), date(2025, 5, 1), date(2027, 12, 27)])
def test_no_holiday(day):
    assert not is_holiday(day)


def test_workdays_around_easter():
    assert occurrences("workdays", date(2025, 4, 14), date(2025, 4, 25)) == [
        date(2025, 4, 14),
        date(2025, 4, 15),
        date(2025, 4, 16),
        date(2025, 4, 17),
        date(2025, 4, 22),
        date(2025, 4, 23),
        date(2025, 4, 24),
        date(2025, 4, 25),
    ]


def test_every_two_weeks_counts_from_the_monday_of_the_start_week():
    assert occurrences("every 2 weeks on MO,FR", date(2026, 6, 3), date(2026, 6, 30)) == [
        date(2026, 6, 5),
        date(2026, 6, 15),
        date(2026, 6, 19),
        date(2026, 6, 29),
    ]


def test_every_three_weeks_and_every_week():
    assert occurrences("every 3 weeks on SU", date(2026, 6, 7), date(2026, 7, 31)) == [date(2026, 6, 7), date(2026, 6, 28), date(2026, 7, 19)]
    assert occurrences("every 1 weeks on WE", date(2026, 6, 1), date(2026, 6, 20)) == occurrences("weekly on WE", date(2026, 6, 1), date(2026, 6, 20))


def test_monthly_on_a_late_day():
    assert occurrences("monthly on 31", date(2028, 1, 1), date(2028, 4, 30)) == [
        date(2028, 1, 31),
        date(2028, 2, 29),
        date(2028, 3, 31),
        date(2028, 4, 30),
    ]
    assert occurrences("monthly on 30", date(2026, 2, 1), date(2026, 3, 31)) == [date(2026, 2, 28), date(2026, 3, 30)]
    assert occurrences("monthly on 29", date(2027, 2, 1), date(2027, 2, 28)) == [date(2027, 2, 28)]


@pytest.mark.parametrize(
    ("rule", "start", "end", "expected"),
    [
        ("last SU of month", date(2026, 3, 1), date(2026, 3, 31), [date(2026, 3, 29)]),
        ("last FR of month", date(2026, 7, 1), date(2026, 7, 31), [date(2026, 7, 31)]),
        ("fourth TH of month", date(2026, 11, 1), date(2026, 11, 30), [date(2026, 11, 26)]),
        ("first MO of month", date(2026, 6, 1), date(2026, 7, 31), [date(2026, 6, 1), date(2026, 7, 6)]),
        ("  Second   tu  of   MONTH ", date(2026, 9, 1), date(2026, 10, 31), [date(2026, 9, 8), date(2026, 10, 13)]),
        ("third sa of month", date(2026, 8, 16), date(2026, 8, 31), []),
    ],
)
def test_nth_weekday_of_month(rule, start, end, expected):
    assert occurrences(rule, start, end) == expected


def test_first_and_last_workday_of_month():
    assert occurrences("first workday of month", date(2026, 1, 1), date(2026, 2, 28)) == [date(2026, 1, 5), date(2026, 2, 2)]
    assert occurrences("first workday of month", date(2027, 1, 1), date(2027, 1, 31)) == [date(2027, 1, 4)]
    assert occurrences("last workday of month", date(2024, 3, 1), date(2024, 4, 30)) == [date(2024, 3, 28), date(2024, 4, 30)]
    assert occurrences("last workday of month", date(2026, 12, 1), date(2026, 12, 31)) == [date(2026, 12, 31)]


def test_shift_holidays():
    assert occurrences("monthly on 1, shift holidays", date(2026, 1, 1), date(2026, 8, 31)) == [
        date(2026, 1, 5),
        date(2026, 2, 2),
        date(2026, 3, 2),
        date(2026, 4, 1),
        date(2026, 5, 1),
        date(2026, 6, 1),
        date(2026, 7, 1),
        date(2026, 8, 3),
    ]


def test_shift_collapses_duplicates_and_drops_dates_after_the_end():
    assert occurrences("daily, shift holidays", date(2026, 4, 3), date(2026, 4, 7)) == [date(2026, 4, 7)]
    assert occurrences("daily ,  Shift Holidays", date(2026, 12, 24), date(2026, 12, 27)) == [date(2026, 12, 24)]
    assert occurrences("weekly on SA, shift holidays", date(2026, 7, 25), date(2026, 8, 8)) == [date(2026, 7, 27), date(2026, 8, 3)]


def test_range_edges():
    assert occurrences("daily", date(2026, 5, 2), date(2026, 5, 1)) == []
    assert occurrences("weekly on FR", date(2026, 5, 1), date(2026, 5, 1)) == [date(2026, 5, 1)]
    assert occurrences("weekly on mo , we", date(2026, 6, 1), date(2026, 6, 3)) == [date(2026, 6, 1), date(2026, 6, 3)]


@pytest.mark.parametrize(
    "rule",
    [
        "hourly",
        "weekly on XX",
        "weekly on ",
        "weekly on MO,,TH",
        "every 0 weeks on MO",
        "monthly on 0",
        "monthly on 32",
        "fifth MO of month",
        "second workday of month",
        "last workday of year",
        "daily, skip holidays",
    ],
)
def test_invalid_rules(rule):
    with pytest.raises(ValueError):
        occurrences(rule, date(2026, 1, 1), date(2026, 12, 31))
