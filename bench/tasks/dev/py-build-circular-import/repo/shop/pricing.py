"""VAT rates of Switzerland and gross prices."""

from decimal import ROUND_HALF_UP, Decimal

from shop.models import OrderLine, Product

VAT_RATES = {
    "standard": Decimal("0.081"),
    "reduced": Decimal("0.026"),
    "accommodation": Decimal("0.038"),
    "exempt": Decimal("0"),
}


def apply_vat(net: Decimal, category: str) -> Decimal:
    """The gross amount of `net` in the VAT category, rounded to 5 Rappen."""
    try:
        rate = VAT_RATES[category]
    except KeyError:
        raise ValueError(f"unknown VAT category: {category}") from None
    gross = net * (1 + rate)
    return ((gross * 20).quantize(Decimal("1"), rounding=ROUND_HALF_UP) / 20).quantize(Decimal("0.01"))


def line_total(line: OrderLine) -> Decimal:
    """The gross total of an order line: gross unit price times quantity."""
    if not isinstance(line.product, Product):
        raise TypeError("an order line needs a Product")
    return line.product.price_with_vat() * line.quantity
