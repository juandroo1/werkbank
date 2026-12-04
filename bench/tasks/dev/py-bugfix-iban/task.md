# Valid IBANs are rejected when they contain spaces or lowercase letters

Members of the club enter their IBAN in the registration form. Many copy it from their e-banking, which shows it in
groups of four (`CH93 0076 2011 6238 5295 7`), and some type it in lowercase. The form rejects all of these as
invalid, although the IBAN itself is correct.

Fix `iban.py` so that:

- Whitespace anywhere in the input is ignored, and letters may be upper or lower case.
- Any other character (for example `-` or `.`) still makes the IBAN invalid.
- Only Swiss IBANs are accepted: country code `CH`, 21 characters without spaces, check digits by ISO 13616
  (mod 97 equals 1).
- `format_iban` accepts every input that `is_valid_iban` accepts and returns it in upper case, in groups of four
  separated by single spaces. For an invalid IBAN it raises a `ValueError`.

Keep the interface: `is_valid_iban(raw: str) -> bool` and `format_iban(raw: str) -> str`. The existing tests in
`tests/` must keep passing.
