import dataclasses
import datetime
from decimal import Decimal

import pytest

import report
from report import RegionSummary, Sale, build_report, parse_rows, render, summarize


def sale(region, product, quantity, price, day=3):
    return Sale(datetime.date(2026, 11, day), region, product, quantity, Decimal(price))


def test_sale_and_summary_are_frozen_dataclasses_with_the_given_fields():
    assert [f.name for f in dataclasses.fields(Sale)] == ["date", "region", "product", "quantity", "unit_price"]
    assert [f.name for f in dataclasses.fields(RegionSummary)] == ["region", "quantity", "revenue", "top_product"]
    with pytest.raises(dataclasses.FrozenInstanceError):
        sale("Bern", "Day pass", 1, "13.60").quantity = 2


def test_parse_rows_skips_header_blank_lines_and_comments():
    lines = ["Date;Region;Product;Quantity;Unit_price", "", "  # note", " 2026-11-04 ; Bern ; Day pass ; 2 ; 13.60 "]
    assert parse_rows(lines) == [Sale(datetime.date(2026, 11, 4), "Bern", "Day pass", 2, Decimal("13.60"))]


def test_parse_rows_keeps_the_order_and_accepts_any_iterable():
    lines = iter(["2026-11-05;Thun;A;1;1.00", "2026-11-03;Bern;B;2;2.00"])
    assert [row.region for row in parse_rows(lines)] == ["Thun", "Bern"]


@pytest.mark.parametrize(
    ("line", "message"),
    [
        ("2026-11-03;Bern;Tram ticket;3;-2.80", "line 2: price must not be negative"),
        ("2026-11-03;Bern;;3;2.80", "line 2: region and product must not be empty"),
        ("2026-13-03;Bern;Tram ticket;3;2.80", "line 2: invalid date '2026-13-03'"),
    ],
)
def test_parse_rows_counts_every_line_for_the_message(line, message):
    with pytest.raises(ValueError, match=f"^{message}$"):
        parse_rows(["", line])


def test_summarize_orders_by_revenue_then_name_and_does_not_round():
    sales = [
        sale("Thun", "Day pass", 1, "10.005"),
        sale("Bern", "Tram ticket", 2, "5.0025"),
        sale("Biel", "Day pass", 1, "20"),
    ]
    assert summarize(sales) == [
        RegionSummary("Biel", 1, Decimal("20"), "Day pass"),
        RegionSummary("Bern", 2, Decimal("10.0050"), "Tram ticket"),
        RegionSummary("Thun", 1, Decimal("10.005"), "Day pass"),
    ]


def test_summarize_picks_the_top_product_by_revenue_and_name_on_a_tie():
    sales = [sale("Bern", "Tram ticket", 5, "2.00"), sale("Bern", "Day pass", 1, "10.00"), sale("Bern", "Bike", 1, "3")]
    assert summarize(sales)[0].top_product == "Day pass"
    assert summarize(sales)[0].quantity == 7


def test_summarize_without_sales_is_empty():
    assert summarize([]) == []


def test_render_formats_rounded_amounts_with_apostrophes():
    text = render([RegionSummary("Bern", 3, Decimal("1234.565"), "Annual pass, reduced")])
    assert text == (
        "Region     Qty       Revenue  Top product\n"
        "-----------------------------------------\n"
        "Bern         3      1'234.57  Annual pass, reduced\n"
        "-----------------------------------------\n"
        "Total        3      1'234.57\n"
    )


def test_render_without_summaries():
    assert render([]) == "No sales.\n"


def test_build_report_is_the_three_steps(monkeypatch):
    calls = []
    monkeypatch.setattr(report, "parse_rows", lambda lines: calls.append("parse") or ["rows"])
    monkeypatch.setattr(report, "summarize", lambda rows: calls.append(("summarize", rows)) or ["summary"])
    monkeypatch.setattr(report, "render", lambda summaries: calls.append(("render", summaries)) or "text")
    assert build_report(["x"]) == "text"
    assert calls == ["parse", ("summarize", ["rows"]), ("render", ["summary"])]


def test_output_is_unchanged_for_a_larger_month():
    lines = ["date;region;product;quantity;unit_price"]
    for day in range(1, 29):
        lines.append(f"2026-11-{day:02d};Bern;Tram ticket;{day};2.80")
        lines.append(f"2026-11-{day:02d};Thun;Day pass;{day % 3 + 1};13.60")
        lines.append(f"2026-11-{day:02d};Biel;Annual pass;1;890.00")
    text = build_report(lines)
    assert text.splitlines()[2] == "Biel        28     24'920.00  Annual pass"
    assert text.splitlines()[-1] == "Total      490     26'818.40"
