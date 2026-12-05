import io
import zipfile

from exporters.registry import register


@register("xlsx", aliases=("xls", "excel"))
class XlsxExporter:
    def export(self, rows: list[dict[str, str]]) -> bytes:
        buffer = io.BytesIO()
        with zipfile.ZipFile(buffer, "w") as archive:
            cells = "".join(f"<row>{''.join(f'<c>{value}</c>' for value in row.values())}</row>" for row in rows)
            archive.writestr("sheet1.xml", f"<sheet>{cells}</sheet>")
        return buffer.getvalue()
