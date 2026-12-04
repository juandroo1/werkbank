from datetime import date
from decimal import Decimal

import pytest

from model import Expense
from parser import parse_expenses
from report import render_report, total


def test_currency_defaults_to_chf():
    assert Expense(date(2026, 11, 3), "Taxi", Decimal("12.00")).currency == "CHF"


def test_parses_the_optional_currency():
    expenses = parse_expenses("2026-11-03;Taxi Berlin;23.50;EUR\n2026-11-04;Lunch;18.40\n2026-11-05;Hotel;120.00;usd\n")
    assert [expense.currency for expense in expenses] == ["EUR", "CHF", "USD"]
    assert expenses[0].amount == Decimal("23.50")


def test_unknown_currency_names_the_line():
    with pytest.raises(ValueError) as error:
        parse_expenses("2026-11-03;Taxi;12.00\n2026-11-04;Taxi;9.00;GBP\n")
    assert str(error.value).startswith("line 2:")


def test_five_fields_name_the_line():
    with pytest.raises(ValueError) as error:
        parse_expenses("2026-11-03;Taxi;12.00;CHF;extra\n")
    assert str(error.value).startswith("line 1:")


def test_report_in_chf_only_is_unchanged():
    expenses = [Expense(date(2026, 11, 3), "Taxi", Decimal("23.50"), "CHF")]
    report = render_report(expenses)
    assert "CHF" not in report
    assert report.endswith("\nTotal: 23.50\n")


def test_mixed_report_shows_currencies_and_totals_per_currency():
    expenses = [
        Expense(date(2026, 11, 4), "Taxi Berlin", Decimal("23.50"), "EUR"),
        Expense(date(2026, 11, 3), "Train Bern-Zürich", Decimal("51.00")),
        Expense(date(2026, 11, 5), "Lunch", Decimal("18.40"), "CHF"),
        Expense(date(2026, 11, 6), "Museum", Decimal("12.00"), "EUR"),
    ]
    lines = render_report(expenses).splitlines()
    assert lines[0].startswith("2026-11-03  Train Bern-Zürich")
    assert lines[0].endswith("51.00 CHF")
    assert lines[1].endswith("23.50 EUR")
    assert lines[-2:] == ["Total CHF: 69.40", "Total EUR: 35.50"]
    assert not any(line.startswith("Total:") for line in lines)


def test_report_in_one_other_currency_names_it():
    expenses = [Expense(date(2026, 11, 3), "Hotel", Decimal("120.00"), "USD")]
    lines = render_report(expenses).splitlines()
    assert lines[0].endswith("120.00 USD")
    assert lines[-1] == "Total USD: 120.00"


def test_total_of_one_currency():
    expenses = [Expense(date(2026, 11, 3), "Taxi", Decimal("23.50"), "EUR"), Expense(date(2026, 11, 4), "Bus", Decimal("2.50"), "EUR")]
    assert total(expenses) == Decimal("26.00")


def test_total_of_mixed_currencies_is_an_error():
    with pytest.raises(ValueError):
        total([Expense(date(2026, 11, 3), "Taxi", Decimal("23.50"), "EUR"), Expense(date(2026, 11, 4), "Bus", Decimal("2.50"))])
