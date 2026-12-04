# Invoice totals are sometimes 5 Rappen too low

Customers report that some invoices are 5 Rappen too low. Example: 3 pencils at CHF 0.675 should come to CHF 2.05,
but the invoice says CHF 2.00.

Swiss cash rounding rounds to the nearest 0.05. An amount exactly half way between two steps rounds up: 2.025 becomes
2.05, 1.075 becomes 1.10.

Fix the rounding in `invoice.py`. Keep the interface:

- `round_to_rappen(amount: Decimal) -> Decimal` returns the rounded amount with two decimal places.
- `Invoice.total() -> Decimal` returns the rounded total.

The existing tests in `tests/` must keep passing.
