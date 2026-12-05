import dataclasses
import datetime
from pathlib import Path

import pytest

from timetable.board import filter_platform, format_line, next_departures, render
from timetable.model import Departure

T = datetime.time
ROOT = Path(__file__).resolve().parent.parent


def test_fields_after_both_branches():
    assert [field.name for field in dataclasses.fields(Departure)] == ["line", "destination", "departure", "platform"]
    assert Departure("9", "Wabern", T(12, 4)).platform is None


def test_the_old_name_is_gone():
    with pytest.raises(TypeError):
        Departure("9", "Wabern", dep_time=T(12, 4))
    assert not hasattr(Departure("9", "Wabern", T(12, 4)), "dep_time")


def test_platform_on_the_board():
    assert format_line(Departure("S1", "Thun", T(12, 10), "3")) == "S1  Thun                  12:10  Gleis 3"
    assert format_line(Departure("9", "Wabern", T(12, 4))) == "9   Wabern                12:04"


def test_filter_platform_keeps_the_order():
    departures = [
        Departure("S1", "Thun", T(12, 10), "3"),
        Departure("IC", "Zürich HB", T(12, 2), "7"),
        Departure("S2", "Langnau", T(12, 5), "3"),
        Departure("9", "Wabern", T(12, 4)),
    ]
    assert [d.line for d in filter_platform(departures, "3")] == ["S1", "S2"]
    assert filter_platform(departures, "1") == []


def test_render_with_both_changes():
    departures = [Departure("S1", "Thun", T(12, 10), "3"), Departure("9", "Wabern", T(12, 4)), Departure("6", "Worb Dorf", T(11, 0))]
    assert render(departures, T(12, 0)) == "9   Wabern                12:04\nS1  Thun                  12:10  Gleis 3\n"
    assert [d.departure for d in next_departures(departures, T(12, 5))] == [T(12, 10)]


def test_no_conflict_markers_are_left():
    for path in (ROOT / "timetable").rglob("*.py"):
        text = path.read_text(encoding="utf-8")
        for marker in ("<<<<<<<", "=======", ">>>>>>>"):
            assert marker not in text, f"{marker} in {path}"
