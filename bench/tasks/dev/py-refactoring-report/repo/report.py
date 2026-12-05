"""Monthly sales report per region.

Input lines look like `2026-11-03;Bern;Tram ticket;3;2.80`: date, region, product, quantity, unit price in CHF.
"""

import datetime
from decimal import ROUND_HALF_UP, Decimal, InvalidOperation
from typing import Iterable


def build_report(lines: Iterable[str]) -> str:
    """Builds the text report for the given lines."""
    regions: dict[str, dict] = {}
    count = 0
    for number, raw in enumerate(lines, start=1):
        line = raw.strip()
        # blank lines and comments are allowed anywhere
        if not line or line.startswith("#"):
            continue
        # the export from the till system starts with a header
        if line.lower().startswith("date;"):
            continue
        parts = [part.strip() for part in line.split(";")]
        if len(parts) != 5:
            raise ValueError(f"line {number}: expected 5 fields, got {len(parts)}")
        try:
            date = datetime.date.fromisoformat(parts[0])
        except ValueError:
            raise ValueError(f"line {number}: invalid date {parts[0]!r}") from None
        region = parts[1]
        product = parts[2]
        if not region or not product:
            raise ValueError(f"line {number}: region and product must not be empty")
        try:
            quantity = int(parts[3])
        except ValueError:
            raise ValueError(f"line {number}: invalid quantity {parts[3]!r}") from None
        if quantity <= 0:
            raise ValueError(f"line {number}: quantity must be positive")
        try:
            price = Decimal(parts[4])
        except InvalidOperation:
            raise ValueError(f"line {number}: invalid price {parts[4]!r}") from None
        if price < 0:
            raise ValueError(f"line {number}: price must not be negative")
        count += 1
        entry = regions.setdefault(region, {"quantity": 0, "revenue": Decimal("0"), "products": {}})
        entry["quantity"] += quantity
        entry["revenue"] += quantity * price
        entry["products"][product] = entry["products"].get(product, Decimal("0")) + quantity * price

    if count == 0:
        return "No sales.\n"

    # regions with the highest revenue first, then by name
    order = sorted(regions, key=lambda name: (-regions[name]["revenue"], name))
    width = max(len("Region"), *(len(name) for name in order))
    out = []
    out.append(f"{'Region':<{width}}  {'Qty':>6}  {'Revenue':>12}  Top product")
    out.append("-" * (width + 2 + 6 + 2 + 12 + 2 + len("Top product")))
    total_quantity = 0
    total_revenue = Decimal("0")
    for name in order:
        entry = regions[name]
        # the product with the highest revenue; on a tie the first in alphabetical order
        top = sorted(entry["products"].items(), key=lambda item: (-item[1], item[0]))[0][0]
        revenue = entry["revenue"].quantize(Decimal("0.01"), rounding=ROUND_HALF_UP)
        amount = f"{revenue:,.2f}".replace(",", "'")
        out.append(f"{name:<{width}}  {entry['quantity']:>6}  {amount:>12}  {top}")
        total_quantity += entry["quantity"]
        total_revenue += entry["revenue"]
    out.append("-" * (width + 2 + 6 + 2 + 12 + 2 + len("Top product")))
    total = total_revenue.quantize(Decimal("0.01"), rounding=ROUND_HALF_UP)
    amount = f"{total:,.2f}".replace(",", "'")
    out.append(f"{'Total':<{width}}  {total_quantity:>6}  {amount:>12}")
    return "\n".join(out) + "\n"
