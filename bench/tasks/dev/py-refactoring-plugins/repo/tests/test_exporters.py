import json

import pytest

import exporters

ROWS = [{"name": "Anna", "city": "Bern"}, {"name": "Beat", "city": "Thun"}]


def test_available():
    assert exporters.available() == ["csv", "json", "pdf", "xlsx"]


def test_csv():
    assert exporters.get("csv").export(ROWS) == b"name,city\nAnna,Bern\nBeat,Thun\n"


def test_json():
    assert json.loads(exporters.get("json").export(ROWS)) == ROWS


def test_pdf():
    data = exporters.get("pdf").export(ROWS)
    assert data.startswith(b"%PDF-1.4\n")
    assert b"Anna | Bern" in data


def test_xlsx_and_aliases():
    assert exporters.get("excel") is exporters.get("xlsx")
    assert exporters.get("xls").export(ROWS)[:2] == b"PK"


def test_unknown():
    with pytest.raises(KeyError, match="unknown exporter 'odt'; available: csv, json, pdf, xlsx"):
        exporters.get("odt")
