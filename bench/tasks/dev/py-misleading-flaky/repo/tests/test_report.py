from datetime import date

from members import Registry
from report import annual_report


def small_club() -> Registry:
    registry = Registry()
    registry.add("Anna", date(2019, 3, 1))
    registry.add("Beat", date(2021, 6, 15), ["vorstand"])
    return registry


def test_report_of_a_small_club():
    assert annual_report(small_club(), range(2019, 2022)) == (
        "Active members\n"
        "  2019: 1\n"
        "  2020: 1\n"
        "  2021: 2\n"
        "Tags\n"
        "  since-2019: 1\n"
        "  since-2021: 1\n"
        "  vorstand: 1\n"
        "Fees 2021: CHF 160\n"
    )


def test_report_after_a_member_left():
    registry = small_club()
    registry.add("Carla", date(2020, 1, 10))
    registry.leave("Anna", date(2020, 12, 31))
    report = annual_report(registry, range(2019, 2022))
    assert "  2020: 2\n" in report
    assert "  2021: 2\n" in report
