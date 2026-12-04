"""The text report: one row per endpoint."""

from typing import Sequence

from logtool.aggregate import EndpointStats

SORT_KEYS = ("requests", "errors", "endpoint")


def sort_stats(stats: Sequence[EndpointStats], key: str) -> list[EndpointStats]:
    """Sorts by requests or errors (most first) or by endpoint name; ties are broken by endpoint name."""
    if key == "requests":
        return sorted(stats, key=lambda s: (-s.requests, s.endpoint))
    if key == "errors":
        return sorted(stats, key=lambda s: (-s.errors, s.endpoint))
    if key == "endpoint":
        return sorted(stats, key=lambda s: s.endpoint)
    raise ValueError(f"unknown sort key: {key}")


def render(stats: Sequence[EndpointStats], skipped: int = 0) -> str:
    """The report as text. Columns: endpoint, requests, errors, error rate in percent."""
    header = ("Endpoint", "Requests", "Errors", "Error %")
    rows = [(s.endpoint, str(s.requests), str(s.errors), f"{s.error_rate * 100:.1f}") for s in stats]
    widths = [max(len(row[i]) for row in [header, *rows]) for i in range(len(header))]
    lines = []
    for row in [header, *rows]:
        cells = [row[0].ljust(widths[0])] + [cell.rjust(width) for cell, width in zip(row[1:], widths[1:])]
        lines.append("  ".join(cells).rstrip())
    lines.insert(1, "  ".join("-" * width for width in widths))
    total = sum(s.requests for s in stats)
    lines.append("")
    lines.append(f"{total} requests, {len(stats)} endpoints")
    if skipped:
        lines.append(f"{skipped} lines skipped (unknown format)")
    return "\n".join(lines) + "\n"
