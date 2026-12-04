from decimal import Decimal

from invoice import Invoice, format_chf, round_to_rappen


def test_total_of_several_lines():
    invoice = Invoice("Muster AG")
    invoice.add("Coffee", 2, "4.50")
    invoice.add("Croissant", 3, "1.10")
    assert invoice.total() == Decimal("12.30")


def test_rounds_down_to_5_rappen():
    assert round_to_rappen(Decimal("4.42")) == Decimal("4.40")


def test_rounds_up_to_5_rappen():
    assert round_to_rappen(Decimal("4.48")) == Decimal("4.50")


def test_empty_invoice():
    assert Invoice("Muster AG").total() == Decimal("0.00")


def test_format():
    assert format_chf(Decimal("12.3")) == "CHF 12.30"
