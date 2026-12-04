from pathlib import Path

import pytest

from importer import Member, import_members

SAMPLES = Path(__file__).resolve().parent.parent / "samples"


def test_old_export():
    assert import_members((SAMPLES / "old-export.csv").read_bytes()) == [
        Member("Schär", "Bänz", "baenz@example.ch", "Münsingen"),
        Member("Wyss", "Ruth", "ruth.wyss@example.ch", "Bern"),
    ]


def test_utf8_with_semicolons():
    data = "Ort;Name;Vorname;E-Mail\nThun;Zürcher;Lea;lea@example.ch\n".encode("utf-8")
    assert import_members(data) == [Member("Zürcher", "Lea", "lea@example.ch", "Thun")]


def test_rows_without_name_are_skipped():
    data = b"Name,Vorname,E-Mail,Ort\n,Nobody,,\nMeier,Hans,hans@example.ch,Biel\n"
    assert [member.name for member in import_members(data)] == ["Meier"]


def test_missing_column():
    with pytest.raises(ValueError, match="missing columns: Ort"):
        import_members(b"Name,Vorname,E-Mail\nMeier,Hans,hans@example.ch\n")
