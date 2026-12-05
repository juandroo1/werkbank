"""Products and order lines."""

from dataclasses import dataclass
from decimal import Decimal

from shop.pricing import apply_vat, line_total


@dataclass(frozen=True)
class Product:
    sku: str
    name: str
    net_price: Decimal
    vat_category: str = "standard"

    def price_with_vat(self) -> Decimal:
        """The gross price in CHF, rounded to 5 Rappen."""
        return apply_vat(self.net_price, self.vat_category)


@dataclass(frozen=True)
class OrderLine:
    product: Product
    quantity: int

    def __post_init__(self) -> None:
        if self.quantity <= 0:
            raise ValueError("quantity must be positive")

    def total(self) -> Decimal:
        """The gross total of this line in CHF."""
        return line_total(self)
