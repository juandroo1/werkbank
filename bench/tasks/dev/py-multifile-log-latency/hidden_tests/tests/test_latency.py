import io
from pathlib import Path

import pytest

from logtool.aggregate import EndpointStats, per_endpoint
from logtool.cli import main
from logtool.parser import parse_line, parse_lines
from logtool.report import render, sort_stats

FIXTURES = Path(__file__).resolve().parent.parent / "fixtures"
BASE = '203.0.113.5 - - [04/Dec/2026:08:15:{s:02d} +0100] "GET {path} HTTP/1.1" {status} 512 "-" "BernMobil/3.2 (Android 14)"'


def line(path="/api/stops", status=200, rt=None, s=0):
    text = BASE.format(path=path, status=status, s=s)
    return text if rt is None else f"{text} rt={rt}"


def test_response_time_in_milliseconds():
    request = parse_line(line(rt="0.084"))
    assert request is not None
    assert request.duration_ms == pytest.approx(84.0)
    assert parse_line(line(rt="1.5")).duration_ms == pytest.approx(1500.0)


def test_missing_and_dash_response_time_is_none():
    assert parse_line(line()).duration_ms is None
    assert parse_line(line(status=504, rt="-")).duration_ms is None


def test_lines_with_and_without_response_time_are_both_valid():
    result = parse_lines([line(rt="0.010"), line(), line(rt="-"), "garbage"])
    assert len(result.requests) == 3
    assert result.skipped == 1


def test_duration_is_the_last_field_with_a_default():
    assert list(EndpointStats.__dataclass_fields__)[-1] == "p95_ms"
    request = parse_line(line(rt="0.002"))
    assert list(type(request).__dataclass_fields__)[-1] == "duration_ms"
    assert EndpointStats("/a", 1, 0).p95_ms is None


@pytest.mark.parametrize(
    ("durations", "p95"),
    [
        ([0.007], 7.0),
        ([i / 1000 for i in range(1, 21)], 19.0),
        ([i / 1000 for i in range(21, 0, -1)], 20.0),
        ([0.100] * 19 + [5.000], 100.0),
        ([0.100] * 18 + [5.000, 6.000], 5000.0),
    ],
)
def test_p95_by_nearest_rank(durations, p95):
    lines = [line(rt=f"{d:.3f}", s=i % 60) for i, d in enumerate(durations)]
    [stats] = per_endpoint(parse_lines(lines).requests)
    assert stats.p95_ms == pytest.approx(p95)
    assert stats.requests == len(durations)


def test_requests_without_duration_are_left_out_of_the_percentile():
    lines = [line(rt="0.010"), line(), line(rt="-", status=504), line(rt="0.030")]
    [stats] = per_endpoint(parse_lines(lines).requests)
    assert (stats.requests, stats.errors) == (4, 1)
    assert stats.p95_ms == pytest.approx(30.0)


def test_endpoint_without_durations_has_no_percentile():
    stats = per_endpoint(parse_lines([line("/api/lines/7"), line("/api/lines/8")]).requests)
    assert stats == [EndpointStats("/api/lines/{id}", 2, 0, None)]


def test_report_column():
    text = render([EndpointStats("/a", 3, 1, 1234.5678), EndpointStats("/b", 1, 0, None)]).splitlines()
    assert text[0].split() == ["Endpoint", "Requests", "Errors", "Error", "%", "p95", "ms"]
    assert text[0].endswith("Error %  p95 ms")
    assert text[2].split() == ["/a", "3", "1", "33.3", "1234.6"]
    assert text[3].split() == ["/b", "1", "0", "0.0", "-"]


def test_sort_by_p95():
    stats = [
        EndpointStats("/c", 1, 0, None),
        EndpointStats("/b", 1, 0, 50.0),
        EndpointStats("/a", 1, 0, None),
        EndpointStats("/d", 1, 0, 80.0),
        EndpointStats("/a2", 1, 0, 50.0),
    ]
    assert [s.endpoint for s in sort_stats(stats, "p95")] == ["/d", "/a2", "/b", "/a", "/c"]


def run(*args):
    out = io.StringIO()
    assert main([*args], out=out) == 0
    return out.getvalue().splitlines()


def test_cli_sorts_a_day_of_logs_by_p95():
    rows = run(str(FIXTURES / "access-2026-12-04.log"), "--sort", "p95", "--top", "3")
    assert [row.split() for row in rows[2:5]] == [
        ["/api/tickets", "18", "0", "0.0", "5010.0"],
        ["/api/lines/{id}/timetable", "42", "1", "2.4", "923.0"],
        ["/api/stops", "23", "1", "4.3", "616.0"],
    ]


def test_cli_on_logs_from_before_the_release():
    rows = run(str(FIXTURES / "access-2026-12-03.log"), "--top", "0")
    body = [row for row in rows[2:] if row.startswith("/")]
    assert body and all(row.split()[-1] == "-" for row in body)
    assert rows[-1] == "1 lines skipped (unknown format)"


def test_cli_server_errors_by_p95_over_two_days():
    rows = run(
        str(FIXTURES / "access-2026-12-03.log"),
        str(FIXTURES / "access-2026-12-04.log"),
        "--status", "5xx", "--sort", "p95", "--top", "2",
    )
    assert [row.split()[0] for row in rows[2:4]] == ["/api/search", "/api/lines/{id}/timetable"]
    assert rows[2].split()[-1] == "1313.0"
