import datetime

from logtool.parser import parse_line, parse_lines

LINE = '203.0.113.5 - - [04/Dec/2026:08:15:02 +0100] "GET /api/stops/1234/departures?limit=5 HTTP/1.1" 200 512 "-" "BernMobil/3.2 (Android 14)"'


def test_parse_line():
    request = parse_line(LINE)
    assert request is not None
    assert request.ip == "203.0.113.5"
    assert request.time == datetime.datetime(2026, 12, 4, 7, 15, 2, tzinfo=datetime.timezone.utc)
    assert request.method == "GET"
    assert request.path == "/api/stops/1234/departures"
    assert request.query == "limit=5"
    assert request.status == 200
    assert request.size == 512
    assert request.user_agent == "BernMobil/3.2 (Android 14)"


def test_unknown_method_is_other():
    request = parse_line(LINE.replace('"GET ', '"PROPFIND '))
    assert request is not None and request.method == "OTHER"


def test_size_dash_is_zero():
    request = parse_line(LINE.replace(" 200 512 ", " 204 - "))
    assert request is not None and request.size == 0


def test_other_formats_are_skipped():
    result = parse_lines([LINE, "", "-- log rotated --", '203.0.113.9 - - [garbled', LINE])
    assert len(result.requests) == 2
    assert result.skipped == 2
