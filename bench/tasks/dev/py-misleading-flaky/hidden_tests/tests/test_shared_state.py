from datetime import date

from members import Registry
from report import DEFAULTS, annual_report
from stats import active_count, by_tag


def test_members_get_their_own_tags():
    registry = Registry()
    anna = registry.add("Anna", date(2019, 3, 1))
    dario = registry.add("Dario", date(2023, 2, 1))
    other = Registry().add("Eva", date(2024, 1, 1))
    assert anna.tags == ["since-2019"]
    assert dario.tags == ["since-2023"]
    assert other.tags == ["since-2024"]


def test_a_tag_list_can_be_used_for_several_members():
    registry = Registry()
    board = ["vorstand"]
    beat = registry.add("Beat", date(2021, 6, 15), board)
    carla = registry.add("Carla", date(2022, 1, 10), board)
    assert beat.tags == ["vorstand", "since-2021"]
    assert carla.tags == ["vorstand", "since-2022"]
    assert by_tag(registry) == {"since-2021": 1, "since-2022": 1, "vorstand": 2}


def test_counts_follow_changes():
    registry = Registry()
    registry.add("Anna", date(2019, 3, 1))
    assert active_count(registry, 2020) == 1
    registry.add("Carla", date(2020, 1, 10))
    assert active_count(registry, 2020) == 2
    registry.leave("Anna", date(2019, 12, 31))
    assert active_count(registry, 2020) == 1
    assert active_count(registry, 2019) == 1


def test_registries_are_independent():
    first = Registry()
    first.add("Anna", date(2019, 3, 1))
    second = Registry()
    for index in range(5):
        second.add(f"Member {index}", date(2018, 1, 1))
    assert active_count(first, 2019) == 1
    assert active_count(second, 2019) == 5
    assert active_count(first, 2019) == 1


def test_registries_do_not_share_members():
    current = Registry()
    current.add("Anna", date(2019, 3, 1))
    alumni = Registry()
    assert alumni.members() == []
    alumni.add("Anna", date(2001, 5, 1))
    assert [member.joined for member in current.members()] == [date(2019, 3, 1)]
    backup = Registry({"Gina": current.members()[0]})
    assert [member.name for member in backup.members()] == ["Anna"]
    assert [member.name for member in Registry().members()] == []


def test_tag_statistics_follow_changes():
    registry = Registry()
    registry.add("Anna", date(2019, 3, 1), ["vorstand"])
    assert by_tag(registry) == {"since-2019": 1, "vorstand": 1}
    registry.add("Beat", date(2019, 6, 15), ["vorstand"])
    assert by_tag(registry) == {"since-2019": 2, "vorstand": 2}


def test_options_apply_to_one_report_only():
    registry = Registry()
    registry.add("Anna", date(2019, 3, 1))
    registry.add("Beat", date(2021, 6, 15), ["vorstand"])
    euro = annual_report(registry, range(2020, 2022), currency="EUR", fee=70)
    assert euro.endswith("Fees 2021: EUR 140\n")
    assert annual_report(registry, range(2020, 2022)).endswith("Fees 2021: CHF 160\n")
    assert DEFAULTS == {"currency": "CHF", "fee": 80}


def test_the_same_report_twice():
    def club() -> Registry:
        registry = Registry()
        registry.add("Anna", date(2019, 3, 1))
        registry.add("Beat", date(2021, 6, 15), ["vorstand"])
        registry.add("Carla", date(2020, 1, 10))
        registry.leave("Anna", date(2020, 12, 31))
        return registry

    expected = (
        "Active members\n"
        "  2019: 1\n"
        "  2020: 2\n"
        "  2021: 2\n"
        "Tags\n"
        "  since-2019: 1\n"
        "  since-2020: 1\n"
        "  since-2021: 1\n"
        "  vorstand: 1\n"
        "Fees 2021: CHF 160\n"
    )
    assert annual_report(club(), range(2019, 2022)) == expected
    assert annual_report(club(), range(2019, 2022)) == expected
