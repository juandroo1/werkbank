from pathlib import Path

import pytest

from importer import Member, import_members

SAMPLES = Path(__file__).resolve().parent.parent / "samples"


def test_new_export():
    assert import_members((SAMPLES / "new-export.csv").read_bytes()) == [
        Member("Gerber", "Käthi", "kaethi.gerber@example.ch", "Bern"),
        Member("Müller", "Ueli", "ueli.mueller@example.ch", "Köniz"),
        Member("Rüegsegger, von", "Anna-Lea", "anna@example.ch", "Thun"),
    ]


def test_header_with_more_commas_than_semicolons():
    header = "Name;Vorname;E-Mail;Ort;Hinweise (a, b, c, d, e, f)"
    data = f"{header}\nKeller;Rita;rita@example.ch;Spiez;x, y\n".encode("utf-8")
    assert import_members(data) == [Member("Keller", "Rita", "rita@example.ch", "Spiez")]


def test_comma_export_with_semicolons_in_quoted_columns():
    data = 'Name,Vorname,"Notiz; intern",E-Mail,Ort\nFrei,Urs,"a; b; c; d",urs@example.ch,Biel\n'.encode("cp1252")
    assert import_members(data) == [Member("Frei", "Urs", "urs@example.ch", "Biel")]


def test_new_export_with_bom_and_crlf_and_other_order():
    text = "\ufeffE-Mail;Ort;Vorname;Name;Kommentar (gross, klein)\r\nlea@example.ch;Thun;Lea;Zürcher;\r\n"
    assert import_members(text.encode("utf-8")) == [Member("Zürcher", "Lea", "lea@example.ch", "Thun")]


def test_utf8_without_bom_and_windows_1252_still_work():
    assert import_members("Name;Vorname;E-Mail;Ort\nBühler;Jürg;j@example.ch;Thun\n".encode("utf-8"))[0].first_name == "Jürg"
    assert import_members("Name,Vorname,E-Mail,Ort\nBühler,Jürg,j@example.ch,Thun\n".encode("cp1252"))[0].first_name == "Jürg"


def test_missing_column_is_still_an_error():
    with pytest.raises(ValueError, match="missing columns"):
        import_members("Name;Vorname;E-Mail;Bemerkung (a, b, c, d)\nX;Y;z@example.ch;\n".encode("utf-8"))
