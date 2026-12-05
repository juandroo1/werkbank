"""Workdays for the club office in Bern."""

from datetime import date

# Public holidays in the canton of Bern, 2026.
HOLIDAYS_2026 = {
    date(2026, 1, 1),  # Neujahr
    date(2026, 1, 2),  # Berchtoldstag
    date(2026, 4, 3),  # Karfreitag
    date(2026, 4, 6),  # Ostermontag
    date(2026, 5, 14),  # Auffahrt
    date(2026, 5, 25),  # Pfingstmontag
    date(2026, 8, 1),  # Bundesfeier
    date(2026, 12, 25),  # Weihnachten
    date(2026, 12, 26),  # Stephanstag
}


def is_holiday(day: date) -> bool:
    return day in HOLIDAYS_2026


def is_workday(day: date) -> bool:
    """Monday to Friday and not a public holiday."""
    return day.weekday() < 5 and not is_holiday(day)
