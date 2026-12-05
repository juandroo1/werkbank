import pytest

from client import NotFound, fetch_departures


def test_departures_are_sorted():
    def transport(path):
        assert path == "/api/stops/8507000/departures"
        return {"departures": [{"line": "9", "time": "12:10"}, {"line": "6", "time": "12:04"}]}

    assert [d["line"] for d in fetch_departures(transport, "8507000")] == ["6", "9"]


def test_unknown_stop():
    with pytest.raises(NotFound):
        fetch_departures(lambda path: {"error": "not_found"}, "1")
