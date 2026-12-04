"""An expense as it appears on an expense report."""

from dataclasses import dataclass
from datetime import date
from decimal import Decimal


@dataclass(frozen=True)
class Expense:
    day: date
    description: str
    amount: Decimal
