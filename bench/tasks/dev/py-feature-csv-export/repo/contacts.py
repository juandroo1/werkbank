"""Contacts of the address book, read from the plain text format of the old desktop app."""

from dataclasses import dataclass


@dataclass(frozen=True)
class Contact:
    name: str
    email: str | None = None
    phone: str | None = None
    note: str | None = None


def parse_contacts(text: str) -> list[Contact]:
    """Parses blocks of `key: value` lines, separated by empty lines. Unknown keys are ignored."""
    if not text.strip():
        return []

    contacts = []
    for block in text.strip().split("\n\n"):
        fields = {}
        for line in block.splitlines():
            key, _, value = line.partition(":")
            fields[key.strip().lower()] = value.strip()
        if "name" not in fields:
            raise ValueError(f"contact without name: {block!r}")
        contacts.append(
            Contact(fields["name"], fields.get("email") or None, fields.get("phone") or None, fields.get("note") or None)
        )
    return contacts
