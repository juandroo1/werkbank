import datetime

from timetable.board import format_line, next_departures
from timetable.model import Departure

T = datetime.time


def test_next_departures_skip_the_past():
    departures = [Departure("S1", "Thun", T(12, 10)), Departure("6", "Worb Dorf", T(11, 50)), Departure("9", "Wabern", T(12, 4))]
    assert [d.line for d in next_departures(departures, T(12, 0))] == ["9", "S1"]


def test_format_line():
    assert format_line(Departure("9", "Wabern", T(12, 4))) == "9   Wabern                12:04"


def test_minutes_after():
    assert Departure("9", "Wabern", T(12, 4)).minutes_after(T(11, 50)) == 14
