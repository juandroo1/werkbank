from decimal import Decimal

import pytest

from invoice import Invoice, round_to_rappen


@pytest.mark.parametrize(
    ("amount", "expected"),
    [
        ("2.025", "2.05"),
        ("1.075", "1.10"),
        ("0.025", "0.05"),
        ("0.024", "0.00"),
        ("19.975", "20.00"),
        ("7.10", "7.10"),
    ],
)
def test_half_way_amounts_round_up(amount, expected):
    assert round_to_rappen(Decimal(amount)) == Decimal(expected)


def test_result_has_two_decimal_places():
    assert str(round_to_rappen(Decimal("2.025"))) == "2.05"


def test_invoice_total_rounds_half_way_up():
    invoice = Invoice("Muster AG")
    invoice.add("Pencil", 3, "0.675")
    assert invoice.total() == Decimal("2.05")


def test_large_amounts_stay_exact():
    assert round_to_rappen(Decimal("123456789.975")) == Decimal("123456790.00")
