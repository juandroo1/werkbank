"""Membership invoices."""

from dataclasses import dataclass
from decimal import Decimal

from qrbill import format_amount, qr_reference


@dataclass(frozen=True)
class Invoice:
    member_number: int
    year: int
    amount: Decimal

    @property
    def reference(self) -> str:
        """QR reference: year, member number (6 digits) and 2 for "membership fee"."""
        return qr_reference(f"{self.year}{self.member_number:06d}2")

    def payment_part(self) -> str:
        return f"Reference {self.reference}\nCurrency CHF\nAmount {format_amount(self.amount)}\n"
