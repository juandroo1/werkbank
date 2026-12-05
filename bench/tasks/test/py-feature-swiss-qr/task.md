# References and amounts for QR bills

The membership invoices need the references and the amount format of the Swiss QR bill. Implement the functions in
`qrbill.py`; their signatures stay as they are.

**QR reference** (27 digits, the last one a check digit):

- `qr_reference(payload)`: `payload` has 1 to 26 digits; spaces in it are ignored. It is padded with zeros on the left to
  26 digits, and the check digit is appended (modulo 10, recursive; see below). The result is written in groups from the
  left: first 2 digits, then groups of 5, separated by single spaces, e.g. `21 00000 00003 13947 14300 09017`. Anything
  else (no digits, more than 26 digits, other characters) raises `ValueError`.
- `is_valid_qr_reference(text)`: `True` if `text`, with all spaces removed, has exactly 27 digits and a correct check
  digit; `False` otherwise (never an exception).
- Modulo 10, recursive: start with carry 0; for each digit d from left to right, carry = T[(carry + d) mod 10] with
  T = [0, 9, 4, 6, 8, 2, 7, 1, 3, 5]; the check digit is (10 − carry) mod 10.

**Creditor reference** (ISO 11649):

- `creditor_reference(payload)`: `payload` has 1 to 21 letters A–Z or digits; spaces are ignored and lower-case letters
  count as upper-case. The result is `RF`, two check digits and the payload in upper case, written in groups of 4 from
  the left, e.g. `RF18 5390 0754 7034`. Anything else raises `ValueError`.
- Check digits: move `RF00` to the end of the payload, replace each letter by a number (A = 10, B = 11, …, Z = 35),
  take that number modulo 97; the check digits are 98 minus the result, with two digits (`05`, not `5`).
- `is_valid_creditor_reference(text)`: `True` if `text`, with spaces removed and in upper case, is `RF`, two digits and
  1 to 21 letters or digits, and the whole number (payload, then `RF` and the check digits, letters replaced as above)
  modulo 97 is 1; `False` otherwise.

**Amount**:

- `format_amount(amount)`: two decimals, a space every three digits before the decimal point, e.g. `1 949.75`,
  `380.00`, `1 000 000.00`. Allowed are 0.01 to 999 999 999.99 with at most two decimals; anything else (also `0`,
  negative amounts or `0.005`) raises `ValueError`.

The test in `tests/` must pass.
