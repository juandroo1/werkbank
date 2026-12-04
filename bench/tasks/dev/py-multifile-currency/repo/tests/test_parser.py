from datetime import date
from decimal import Decimal

import pytest

from model import Expense
from parser import parse_expenses


def test_parses_lines():
    text = "# exported 2026-11-30\n2026-11-03;Train Bern-Zürich;51.00\n\n2026-11-05;Lunch;18.40\n"
    assert parse_expenses(text) == [
        Expense(date(2026, 11, 3), "Train Bern-Zürich", Decimal("51.00")),
        Expense(date(2026, 11, 5), "Lunch", Decimal("18.40")),
    ]


def test_wrong_number_of_fields_names_the_line():
    with pytest.raises(ValueError) as error:
        parse_expenses("2026-11-03;Taxi;12.00\n2026-11-04;Taxi\n")
    assert str(error.value).startswith("line 2:")


def test_invalid_amount_names_the_line():
    with pytest.raises(ValueError) as error:
        parse_expenses("2026-11-03;Taxi;twelve\n")
    assert str(error.value).startswith("line 1:")
