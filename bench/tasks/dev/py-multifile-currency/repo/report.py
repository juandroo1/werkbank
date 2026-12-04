"""The expense report as plain text."""

from decimal import Decimal

from model import Expense


def total(expenses: list[Expense]) -> Decimal:
    return sum((expense.amount for expense in expenses), Decimal("0"))


def render_report(expenses: list[Expense]) -> str:
    lines = [
        f"{expense.day.isoformat()}  {expense.description:<30} {expense.amount:>10.2f}"
        for expense in sorted(expenses, key=lambda expense: expense.day)
    ]
    lines.append(f"Total: {total(expenses):.2f}")
    return "\n".join(lines) + "\n"
