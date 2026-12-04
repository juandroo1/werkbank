# Split `build_report` into parse, summarize and render

`build_report` in `report.py` has grown into one long function. We want to reuse the parsing for a new export and
test each step on its own. Please split it into three steps. The output of `build_report` must not change: the
existing tests in `tests/` must keep passing unchanged.

Target design, all in `report.py`:

- `@dataclass(frozen=True) class Sale` with the fields `date: datetime.date`, `region: str`, `product: str`,
  `quantity: int` and `unit_price: Decimal`, in this order.
- `@dataclass(frozen=True) class RegionSummary` with the fields `region: str`, `quantity: int`, `revenue: Decimal`
  and `top_product: str`, in this order.
- `parse_rows(lines: Iterable[str]) -> list[Sale]`: reads the lines as `build_report` does today, including the
  skipped lines and the `ValueError` for invalid lines (same messages).
- `summarize(sales: Iterable[Sale]) -> list[RegionSummary]`: one entry per region, in the order of the report.
  `revenue` is not rounded.
- `render(summaries: Sequence[RegionSummary]) -> str`: the text of the report.
- `build_report(lines)` returns `render(summarize(parse_rows(lines)))`.
