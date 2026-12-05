"""Glyph widths for the PDF engine. Building the table takes a while, so only the PDF exporter imports this."""

WIDTHS = {chr(code): 500 + (code * 7919) % 300 for code in range(0x20, 0x30000) if not 0xD800 <= code <= 0xDFFF}


def text_width(text: str, size: int) -> float:
    return sum(WIDTHS.get(char, 600) for char in text) * size / 1000
