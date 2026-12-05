import pytest

from report import build_report

LINES = [
    "date;region;product;quantity;unit_price",
    "2026-11-03;Bern;Tram ticket;3;2.80",
    "2026-11-03;Thun;Day pass;1;13.60",
    "",
    "# corrected by the office",
    "2026-11-04;Bern;Day pass;2;13.60",
    "2026-11-05;Biel;Tram ticket;10;2.80",
    "2026-11-05;Thun;Tram ticket;4;2.80",
]


def test_report():
    assert build_report(LINES) == (
        "Region     Qty       Revenue  Top product\n"
        "-----------------------------------------\n"
        "Bern         5         35.60  Day pass\n"
        "Biel        10         28.00  Tram ticket\n"
        "Thun         5         24.80  Day pass\n"
        "-----------------------------------------\n"
        "Total       20         88.40\n"
    )


def test_thousands_separator():
    report = build_report(["2026-11-01;Zürich-Oerlikon;Annual pass;3;890.00"])
    assert "2'670.00" in report
    assert report.splitlines()[0].startswith("Region           ")


def test_no_sales():
    assert build_report(["date;region;product;quantity;unit_price", "", "# nothing"]) == "No sales.\n"


@pytest.mark.parametrize(
    ("line", "message"),
    [
        ("2026-11-03;Bern;Tram ticket;3", "line 1: expected 5 fields, got 4"),
        ("03.11.2026;Bern;Tram ticket;3;2.80", "line 1: invalid date '03.11.2026'"),
        ("2026-11-03;Bern;Tram ticket;three;2.80", "line 1: invalid quantity 'three'"),
        ("2026-11-03;Bern;Tram ticket;0;2.80", "line 1: quantity must be positive"),
        ("2026-11-03;Bern;Tram ticket;3;2,80", "line 1: invalid price '2,80'"),
        ("2026-11-03;;Tram ticket;3;2.80", "line 1: region and product must not be empty"),
    ],
)
def test_invalid_lines(line, message):
    with pytest.raises(ValueError, match=f"^{message}$"):
        build_report([line])
