"""Timestamps of the access log, like `04/Dec/2026:08:15:02 +0100`."""

import datetime

_MONTHS = {
    "Jan": 1, "Feb": 2, "Mar": 3, "Apr": 4, "May": 5, "Jun": 6,
    "Jul": 7, "Aug": 8, "Sep": 9, "Oct": 10, "Nov": 11, "Dec": 12,
}


def parse_log_time(text: str) -> datetime.datetime:
    """Parses a log timestamp into an aware datetime. Raises ValueError for anything else."""
    try:
        day, month, rest = text.split("/", 2)
        year, hour, minute, rest = rest.split(":", 3)
        second, offset = rest.split(" ")
        sign = 1 if offset[0] == "+" else -1
        if offset[0] not in "+-" or len(offset) != 5:
            raise ValueError
        delta = datetime.timedelta(hours=int(offset[1:3]), minutes=int(offset[3:5]))
        return datetime.datetime(
            int(year), _MONTHS[month], int(day), int(hour), int(minute), int(second),
            tzinfo=datetime.timezone(sign * delta),
        )
    except (KeyError, ValueError, IndexError):
        raise ValueError(f"invalid log time: {text!r}") from None


def parse_since(text: str) -> datetime.datetime:
    """Parses the `--since` option: ISO 8601 with offset, e.g. `2026-12-04T08:00+01:00`."""
    value = datetime.datetime.fromisoformat(text)
    if value.tzinfo is None:
        raise ValueError("--since needs a UTC offset, e.g. 2026-12-04T08:00+01:00")
    return value
