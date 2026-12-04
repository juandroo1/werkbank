"""Groups paths into endpoints: `/api/stops/1234/departures` becomes `/api/stops/{id}/departures`."""

import re

_NUMBER = re.compile(r"^\d+$")
_UUID = re.compile(r"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$")
_STOP_CODE = re.compile(r"^[A-Z]{2}:\d{7}$")


def endpoint_of(path: str) -> str:
    """The endpoint of a path: ids, UUIDs and stop codes are replaced, a trailing slash is dropped."""
    parts = []
    for part in path.split("/"):
        if _NUMBER.match(part):
            parts.append("{id}")
        elif _UUID.match(part):
            parts.append("{uuid}")
        elif _STOP_CODE.match(part):
            parts.append("{stop}")
        else:
            parts.append(part)
    endpoint = "/".join(parts)
    if len(endpoint) > 1 and endpoint.endswith("/"):
        endpoint = endpoint[:-1]
    return endpoint or "/"
