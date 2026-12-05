import csv
import io

from exporters.registry import register


@register("csv", aliases=("text",))
class CsvExporter:
    def export(self, rows: list[dict[str, str]]) -> bytes:
        if not rows:
            return b""
        buffer = io.StringIO()
        writer = csv.DictWriter(buffer, fieldnames=list(rows[0]), lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)
        return buffer.getvalue().encode("utf-8")
