# Expenses in other currencies

Since the team travels more, receipts come in euros and US dollars too. The receipt scanner now writes an optional
fourth field with the currency: `2026-11-03;Taxi Berlin;23.50;EUR`. Lines with three fields stay valid and are in CHF.

Please support currencies through the whole tool:

- `Expense` (`model.py`) gets a field `currency: str` with the default `"CHF"`.
- `parse_expenses` (`parser.py`) reads the optional fourth field. Allowed currencies are `CHF`, `EUR` and `USD`, also
  in lower case; they are stored in upper case. Any other currency, or more than four fields, raises a `ValueError`
  whose message starts with `line <number>:`, like the existing errors.
- `render_report` (`report.py`): if all expenses are in CHF (or there are none), the report stays exactly as it is
  today. Otherwise each expense line ends with a space and the currency (`... 23.50 EUR`), and the single `Total:`
  line is replaced by one line per currency, sorted by currency code: `Total CHF: 120.00`, `Total EUR: 23.50`.
  Amounts are not converted.
- `total(expenses)` keeps working when all expenses have the same currency; with mixed currencies it raises a
  `ValueError`.
