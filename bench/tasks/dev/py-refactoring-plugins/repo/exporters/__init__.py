"""Export formats for the member list.

    exporter = exporters.get("csv")
    data = exporter.export(rows)

Plugins register themselves with the decorator @register when their module is imported.
"""

from exporters.registry import available, get, register

# Import the plugins so that they register themselves.
from exporters import csv_exporter, json_exporter, pdf_exporter, xlsx_exporter  # noqa: E402, F401

__all__ = ["available", "get", "register"]
