from datetime import date

from calendar_ch import is_workday
from recurrence import occurrences


def test_daily():
    assert occurrences("daily", date(2026, 3, 30), date(2026, 4, 1)) == [date(2026, 3, 30), date(2026, 3, 31), date(2026, 4, 1)]


def test_weekly():
    assert occurrences("weekly on MO,TH", date(2026, 6, 1), date(2026, 6, 10)) == [
        date(2026, 6, 1),
        date(2026, 6, 4),
        date(2026, 6, 8),
    ]


def test_workdays_2026():
    assert not is_workday(date(2026, 4, 3))
    assert not is_workday(date(2026, 4, 4))
    assert is_workday(date(2026, 4, 7))
