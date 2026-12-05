import io
from pathlib import Path

from logtool.aggregate import per_endpoint
from logtool.cli import main
from logtool.parser import parse_lines
from logtool.report import render, sort_stats

FIXTURES = Path(__file__).resolve().parent.parent / "fixtures"


def lines(*specs):
    out = []
    for i, (path, status) in enumerate(specs):
        out.append(f'203.0.113.5 - - [04/Dec/2026:08:15:{i:02d} +0100] "GET {path} HTTP/1.1" {status} 10 "-" "test"')
    return out


def test_errors_are_server_errors_only():
    stats = per_endpoint(parse_lines(lines(("/a", 200), ("/a", 500), ("/a", 404), ("/a", 503))).requests)
    assert [(s.endpoint, s.requests, s.errors) for s in stats] == [("/a", 4, 2)]
    assert stats[0].error_rate == 0.5


def test_render():
    stats = sort_stats(per_endpoint(parse_lines(lines(("/b", 200), ("/a/1", 500), ("/a/2", 200))).requests), "requests")
    text = render(stats, skipped=1).splitlines()
    assert text[0].split()[:5] == ["Endpoint", "Requests", "Errors", "Error", "%"]
    assert set(text[1]) == {"-", " "}
    assert text[2].split()[:4] == ["/a/{id}", "2", "1", "50.0"]
    assert text[3].split()[:4] == ["/b", "1", "0", "0.0"]
    assert text[4:] == ["", "3 requests, 2 endpoints", "1 lines skipped (unknown format)"]


def test_cli_on_a_day_of_logs():
    out = io.StringIO()
    assert main([str(FIXTURES / "access-2026-12-03.log"), "--top", "3"], out=out) == 0
    text = out.getvalue()
    assert text.splitlines()[0].split()[:5] == ["Endpoint", "Requests", "Errors", "Error", "%"]
    assert text.splitlines()[2].startswith("/api/stops/{id}/departures")
    assert "/health" not in text


def test_cli_sort_by_errors_with_status_filter():
    out = io.StringIO()
    main([str(FIXTURES / "access-2026-12-03.log"), "--status", "5xx", "--sort", "errors", "--top", "0"], out=out)
    rows = out.getvalue().splitlines()[2:-2]
    errors = [int(row.split()[2]) for row in rows if row]
    assert errors == sorted(errors, reverse=True)
