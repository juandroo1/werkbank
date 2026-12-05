from decimal import Decimal

from invoice import Invoice


def test_payment_part():
    assert Invoice(4711, 2027, Decimal("380")).payment_part() == (
        "Reference 00 00000 00000 00020 27004 71127\nCurrency CHF\nAmount 380.00\n"
    )
