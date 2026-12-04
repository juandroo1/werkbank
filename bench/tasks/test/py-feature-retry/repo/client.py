"""Client for the timetable API. The transport is injected; production uses HTTP, tests use a fake."""

from typing import Callable


class TransientError(Exception):
    """The API did not answer in time or answered 503: trying again may help."""


class NotFound(Exception):
    """The stop does not exist: trying again does not help."""


Transport = Callable[[str], dict]


def fetch_departures(transport: Transport, stop_id: str) -> list[dict]:
    """The departures of a stop, soonest first."""
    data = transport(f"/api/stops/{stop_id}/departures")
    if data.get("error") == "not_found":
        raise NotFound(stop_id)
    return sorted(data["departures"], key=lambda departure: departure["time"])
