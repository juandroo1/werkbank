from datetime import date
from decimal import Decimal

from model import Expense
from report import render_report, total


def test_report_lists_expenses_by_day_and_total():
    expenses = [
        Expense(date(2026, 11, 5), "Lunch", Decimal("18.40")),
        Expense(date(2026, 11, 3), "Train Bern-Zürich", Decimal("51.00")),
    ]
    lines = render_report(expenses).splitlines()
    assert lines[0].startswith("2026-11-03  Train Bern-Zürich")
    assert lines[0].endswith("51.00")
    assert lines[1].startswith("2026-11-05  Lunch")
    assert lines[-1] == "Total: 69.40"


def test_empty_report():
    assert render_report([]) == "Total: 0.00\n"


def test_total():
    assert total([Expense(date(2026, 11, 3), "Taxi", Decimal("12.50"))]) == Decimal("12.50")
