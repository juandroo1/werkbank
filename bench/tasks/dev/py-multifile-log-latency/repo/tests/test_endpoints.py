import pytest

from logtool.endpoints import endpoint_of


@pytest.mark.parametrize(
    ("path", "endpoint"),
    [
        ("/api/stops/1234/departures", "/api/stops/{id}/departures"),
        ("/api/stops/", "/api/stops"),
        ("/api/trips/0b7e2a52-3c1d-4f7e-9a51-6d2c8e1f0a93", "/api/trips/{uuid}"),
        ("/api/stations/CH:8507000/platforms", "/api/stations/{stop}/platforms"),
        ("/", "/"),
        ("", "/"),
    ],
)
def test_endpoint_of(path, endpoint):
    assert endpoint_of(path) == endpoint
