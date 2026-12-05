"""References and amounts for Swiss QR bills (the club's membership invoices)."""

from decimal import Decimal


def qr_reference(payload: str) -> str:
    raise NotImplementedError


def is_valid_qr_reference(text: str) -> bool:
    raise NotImplementedError


def creditor_reference(payload: str) -> str:
    raise NotImplementedError


def is_valid_creditor_reference(text: str) -> bool:
    raise NotImplementedError


def format_amount(amount: Decimal) -> str:
    raise NotImplementedError
