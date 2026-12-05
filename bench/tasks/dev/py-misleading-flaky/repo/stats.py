"""Statistics for the annual report."""

from functools import cache

from members import Registry

_active: dict[int, int] = {}


def active_count(registry: Registry, year: int) -> int:
    """Members that were in the club for at least one day of the year."""
    if year not in _active:
        _active[year] = sum(
            1
            for member in registry.members()
            if member.joined.year <= year and (member.left is None or member.left.year >= year)
        )
    return _active[year]


@cache  # the report asks for the tags several times
def by_tag(registry: Registry) -> dict[str, int]:
    counts: dict[str, int] = {}
    for member in registry.members():
        for tag in member.tags:
            counts[tag] = counts.get(tag, 0) + 1
    return dict(sorted(counts.items()))
