from exporters._fonts import text_width
from exporters.registry import register


@register("pdf")
class PdfExporter:
    def export(self, rows: list[dict[str, str]]) -> bytes:
        lines = [" | ".join(row.values()) for row in rows]
        width = max((text_width(line, 10) for line in lines), default=0)
        body = "\n".join(lines)
        return f"%PDF-1.4\n% width {width:.0f}\n{body}\n%%EOF\n".encode("utf-8")
