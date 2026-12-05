"""Parses lines of the access log.

The format is described in docs/FORMAT.md. Lines that do not match are counted and skipped, never guessed.
"""

import re
from dataclasses import dataclass
from datetime import datetime
from typing import Iterable, Iterator

from logtool.config import KNOWN_METHODS
from logtool.timeutil import parse_log_time

_LINE = re.compile(
    r'^(?P<ip>\S+) \S+ \S+ \[(?P<time>[^\]]+)\] '
    r'"(?P<method>[A-Z]+) (?P<target>\S+) HTTP/[0-9.]+" '
    r'(?P<status>\d{3}) (?P<size>\d+|-) '
    r'"(?P<referer>[^"]*)" "(?P<agent>[^"]*)"'
)


@dataclass(frozen=True)
class Request:
    ip: str
    time: datetime
    method: str
    path: str
    query: str
    status: int
    size: int
    user_agent: str


@dataclass
class ParseResult:
    requests: list[Request]
    skipped: int


def parse_line(line: str) -> Request | None:
    """The request in `line`, or None if the line does not match the format."""
    match = _LINE.match(line.rstrip("\n"))
    if match is None:
        return None
    try:
        time = parse_log_time(match["time"])
    except ValueError:
        return None
    target = match["target"]
    path, _, query = target.partition("?")
    method = match["method"] if match["method"] in KNOWN_METHODS else "OTHER"
    size = 0 if match["size"] == "-" else int(match["size"])
    return Request(match["ip"], time, method, path, query, int(match["status"]), size, match["agent"])


def iter_requests(lines: Iterable[str]) -> Iterator[Request | None]:
    for line in lines:
        if line.strip():
            yield parse_line(line)


def parse_lines(lines: Iterable[str]) -> ParseResult:
    """All requests in `lines`; blank lines are ignored, lines in another format are counted as skipped."""
    requests: list[Request] = []
    skipped = 0
    for request in iter_requests(lines):
        if request is None:
            skipped += 1
        else:
            requests.append(request)
    return ParseResult(requests, skipped)
