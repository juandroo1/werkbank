"""Statistics per endpoint."""

from dataclasses import dataclass
from typing import Iterable

from logtool.endpoints import endpoint_of
from logtool.parser import Request


@dataclass(frozen=True)
class EndpointStats:
    endpoint: str
    requests: int
    errors: int

    @property
    def error_rate(self) -> float:
        """Share of requests with a status of 500 or more, between 0 and 1."""
        return self.errors / self.requests if self.requests else 0.0


def is_error(request: Request) -> bool:
    """Server errors count; client errors such as 404 are the caller's problem."""
    return request.status >= 500


def per_endpoint(requests: Iterable[Request]) -> list[EndpointStats]:
    """One entry per endpoint, in the order the endpoints first appear."""
    counts: dict[str, list[int]] = {}
    for request in requests:
        entry = counts.setdefault(endpoint_of(request.path), [0, 0])
        entry[0] += 1
        if is_error(request):
            entry[1] += 1
    return [EndpointStats(endpoint, total, errors) for endpoint, (total, errors) in counts.items()]
