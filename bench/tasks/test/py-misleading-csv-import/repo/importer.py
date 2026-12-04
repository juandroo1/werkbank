"""Import of the member list.

The export is a CSV file with a header line. It has the columns `Name`, `Vorname`, `E-Mail` and `Ort` in any order,
possibly with further columns, which are ignored. Fields are separated by `;` or `,`: the separator is the one with
which the header line contains all four columns. Fields may be quoted with `"`.

The text is UTF-8 (with or without byte order mark) or, for old exports, Windows-1252.
"""

import csv
import io
from dataclasses import dataclass

COLUMNS = {"Name": "name", "Vorname": "first_name", "E-Mail": "email", "Ort": "city"}


@dataclass(frozen=True)
class Member:
    name: str
    first_name: str
    email: str
    city: str


def decode(data: bytes) -> str:
    """The text of the export. UTF-8 first (a byte order mark is dropped), then Windows-1252."""
    # TODO: does utf-8-sig really strip the BOM here? The new export starts with EF BB BF.
    try:
        return data.decode("utf-8-sig")
    except UnicodeDecodeError:
        return data.decode("cp1252")


def detect_delimiter(header: str) -> str:
    """The separator of the export: semicolon or comma."""
    return ";" if header.count(";") > header.count(",") else ","


def import_members(data: bytes) -> list[Member]:
    """The members in the export; rows without a name are skipped."""
    text = decode(data)
    header, _, _ = text.partition("\n")
    delimiter = detect_delimiter(header)
    reader = csv.DictReader(io.StringIO(text), delimiter=delimiter)
    missing = [column for column in COLUMNS if column not in (reader.fieldnames or [])]
    if missing:
        raise ValueError(f"missing columns: {', '.join(missing)}")
    members = []
    for row in reader:
        values = {field: (row.get(column) or "").strip() for column, field in COLUMNS.items()}
        if values["name"]:
            members.append(Member(**values))
    return members
