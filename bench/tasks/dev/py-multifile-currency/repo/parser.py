"""Reads expenses from the export of the receipt scanner: one expense per line, `date;description;amount`."""

from datetime import date
from decimal import Decimal, InvalidOperation

from model import Expense


def parse_expenses(text: str) -> list[Expense]:
    expenses = []
    for number, line in enumerate(text.splitlines(), start=1):
        if not line.strip() or line.startswith("#"):
            continue
        fields = [field.strip() for field in line.split(";")]
        if len(fields) != 3:
            raise ValueError(f"line {number}: expected 3 fields, got {len(fields)}")
        day, description, amount = fields
        try:
            expenses.append(Expense(date.fromisoformat(day), description, Decimal(amount)))
        except (ValueError, InvalidOperation) as error:
            raise ValueError(f"line {number}: {error}") from error
    return expenses
