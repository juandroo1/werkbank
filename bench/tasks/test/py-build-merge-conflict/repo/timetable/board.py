"""The text of a departure board."""

import datetime
from typing import Iterable

from timetable.model import Departure


def next_departures(departures: Iterable[Departure], now: datetime.time, count: int = 5) -> list[Departure]:
    """The next `count` departures from `now` on, soonest first."""
<<<<<<< HEAD
    upcoming = [d for d in departures if d.departure >= now]
    return sorted(upcoming, key=lambda d: d.departure)[:count]
=======
    upcoming = [d for d in departures if d.dep_time >= now]
    return sorted(upcoming, key=lambda d: d.dep_time)[:count]


def filter_platform(departures: Iterable[Departure], platform: str) -> list[Departure]:
    """The departures from `platform`, in their order."""
    return [d for d in departures if d.platform == platform]
>>>>>>> platforms


def format_line(departure: Departure) -> str:
<<<<<<< HEAD
    return f"{departure.line:<4}{departure.destination:<22}{departure.departure:%H:%M}"
=======
    text = f"{departure.line:<4}{departure.destination:<22}{departure.dep_time:%H:%M}"
    if departure.platform is not None:
        text += f"  Gleis {departure.platform}"
    return text
>>>>>>> platforms


def render(departures: Iterable[Departure], now: datetime.time) -> str:
    return "\n".join(format_line(d) for d in next_departures(departures, now)) + "\n"
