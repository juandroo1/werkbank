"""Recurring dates for the club calendar: training sessions, committee meetings, invoices."""

from datetime import date, timedelta

_DAYS = {"mo": 0, "tu": 1, "we": 2, "th": 3, "fr": 4, "sa": 5, "su": 6}


def occurrences(rule: str, start: date, end: date) -> list[date]:
    """All dates from start to end (both included) that match the rule, in ascending order."""
    text = rule.strip().lower()
    days = []
    day = start
    while day <= end:
        days.append(day)
        day += timedelta(days=1)

    if text == "daily":
        return days
    if text.startswith("weekly on "):
        wanted = {_DAYS[code.strip()] for code in text.removeprefix("weekly on ").split(",")}
        return [day for day in days if day.weekday() in wanted]
    raise ValueError(f"unknown rule: {rule}")
