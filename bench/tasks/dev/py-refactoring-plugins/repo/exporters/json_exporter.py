import json

from exporters.registry import register


@register("json")
class JsonExporter:
    def export(self, rows: list[dict[str, str]]) -> bytes:
        return json.dumps(rows, ensure_ascii=False, indent=2).encode("utf-8")
