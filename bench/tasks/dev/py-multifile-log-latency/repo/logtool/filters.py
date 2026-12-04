"""Filters over parsed requests."""

from datetime import datetime
from typing import Iterable, Iterator

from logtool.config import IGNORED_PREFIXES
from logtool.parser import Request


def without_noise(requests: Iterable[Request]) -> Iterator[Request]:
    """Leaves out health checks, metrics and static files."""
    for request in requests:
        if not request.path.startswith(IGNORED_PREFIXES):
            yield request


def since(requests: Iterable[Request], start: datetime) -> Iterator[Request]:
    for request in requests:
        if request.time >= start:
            yield request


def with_status(requests: Iterable[Request], status_class: str) -> Iterator[Request]:
    """Keeps requests whose status is in the class, e.g. `5xx`, or exactly the code, e.g. `404`."""
    if len(status_class) == 3 and status_class[1:] == "xx" and status_class[0].isdigit():
        first = int(status_class[0])
        for request in requests:
            if request.status // 100 == first:
                yield request
    elif status_class.isdigit() and len(status_class) == 3:
        code = int(status_class)
        for request in requests:
            if request.status == code:
                yield request
    else:
        raise ValueError(f"invalid status filter: {status_class!r}")


def with_method(requests: Iterable[Request], method: str) -> Iterator[Request]:
    wanted = method.upper()
    for request in requests:
        if request.method == wanted:
            yield request
