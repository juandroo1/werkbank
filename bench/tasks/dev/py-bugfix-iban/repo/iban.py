"""Swiss IBANs: validation and display."""

COUNTRY = "CH"
LENGTH = 21


def _checksum_ok(iban: str) -> bool:
    """ISO 13616: move the first four characters to the end, letters become 10..35, the number mod 97 must be 1."""
    rearranged = iban[4:] + iban[:4]
    digits = "".join(str(int(char, 36)) for char in rearranged)
    return int(digits) % 97 == 1


def is_valid_iban(raw: str) -> bool:
    """True if `raw` is a valid Swiss IBAN."""
    iban = raw.strip()
    if len(iban) != LENGTH or not iban.startswith(COUNTRY):
        return False
    if not (iban.isascii() and iban.isalnum()):
        return False
    return _checksum_ok(iban)


def format_iban(raw: str) -> str:
    """The IBAN in groups of four, as printed on payment slips."""
    if not is_valid_iban(raw):
        raise ValueError(f"not a valid Swiss IBAN: {raw!r}")
    return " ".join(raw[i : i + 4] for i in range(0, len(raw), 4))
