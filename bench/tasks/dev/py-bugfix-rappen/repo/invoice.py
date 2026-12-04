"""Invoices in Swiss francs, with cash rounding to 5 Rappen."""

from dataclasses import dataclass, field
from decimal import Decimal


def round_to_rappen(amount: Decimal) -> Decimal:
    """Rounds an amount in CHF to the nearest 0.05, as cash payments in Switzerland require."""
    return Decimal(str(round(float(amount) * 20) / 20)).quantize(Decimal("0.01"))


def format_chf(amount: Decimal) -> str:
    return f"CHF {amount:.2f}"


@dataclass
class Line:
    description: str
    quantity: int
    unit_price: Decimal

    def amount(self) -> Decimal:
        return self.quantity * self.unit_price


@dataclass
class Invoice:
    customer: str
    lines: list[Line] = field(default_factory=list)

    def add(self, description: str, quantity: int, unit_price: str) -> None:
        self.lines.append(Line(description, quantity, Decimal(unit_price)))

    def subtotal(self) -> Decimal:
        return sum((line.amount() for line in self.lines), Decimal("0"))

    def total(self) -> Decimal:
        return round_to_rappen(self.subtotal())
