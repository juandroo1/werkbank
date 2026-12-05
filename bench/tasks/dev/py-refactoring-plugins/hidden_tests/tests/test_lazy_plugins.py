import json
import os
import subprocess
import sys
import textwrap
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PLUGINS = {"exporters.csv_exporter", "exporters.json_exporter", "exporters.pdf_exporter", "exporters.xlsx_exporter", "exporters._fonts"}


def run(code: str, extra_path: Path | None = None) -> dict:
    """Runs code in a fresh interpreter; the code assigns a JSON-serialisable value to `result`."""
    paths = [str(ROOT)] + ([str(extra_path)] if extra_path else [])
    env = {**os.environ, "PYTHONPATH": os.pathsep.join(paths), "PYTHONDONTWRITEBYTECODE": "1"}
    script = textwrap.dedent(code) + "\nimport json as _json, sys as _sys\nprint(_json.dumps({'result': result, 'modules': sorted(m for m in _sys.modules if m.startswith('exporters') or m.startswith('mdexport'))}))\n"
    completed = subprocess.run([sys.executable, "-c", script], capture_output=True, text=True, cwd=ROOT, env=env, timeout=60)
    assert completed.returncode == 0, completed.stderr
    return json.loads(completed.stdout.strip().splitlines()[-1])


def test_import_and_available_load_no_plugin():
    out = run("import exporters\nresult = exporters.available()")
    assert out["result"] == ["csv", "json", "pdf", "xlsx"]
    assert not PLUGINS & set(out["modules"])


def test_get_loads_only_its_plugin():
    out = run("import exporters\nresult = exporters.get('text').export([{'a': '1'}]).decode()")
    assert out["result"] == "a\n1\n"
    loaded = PLUGINS & set(out["modules"])
    assert loaded == {"exporters.csv_exporter"}


def test_aliases_and_instances():
    out = run(
        """
        import exporters
        result = [exporters.get('xls') is exporters.get('excel') is exporters.get('xlsx'), exporters.get('csv') is exporters.get('text')]
        """
    )
    assert out["result"] == [True, True]
    assert "exporters._fonts" not in out["modules"]


def test_third_party_plugin_is_registered_without_import(tmp_path):
    (tmp_path / "mdexport.py").write_text(
        "class MarkdownExporter:\n"
        "    def export(self, rows):\n"
        "        return ''.join('- ' + ' / '.join(row.values()) + chr(10) for row in rows).encode()\n",
        encoding="utf-8",
    )
    out = run(
        """
        import sys
        import exporters
        exporters.register('md', 'mdexport:MarkdownExporter', aliases=('markdown',))
        before = 'mdexport' in sys.modules
        names = exporters.available()
        data = exporters.get('markdown').export([{'name': 'Anna', 'city': 'Bern'}]).decode()
        result = [before, names, data, exporters.get('md') is exporters.get('markdown')]
        """,
        tmp_path,
    )
    assert out["result"] == [False, ["csv", "json", "md", "pdf", "xlsx"], "- Anna / Bern\n", True]


def test_taken_names_and_aliases():
    out = run(
        """
        import exporters
        result = []
        for name, aliases in [('csv', ()), ('excel', ()), ('ods', ('xls',)), ('ods', ('text',)), ('pdf', ('portable',))]:
            try:
                exporters.register(name, 'somewhere:Something', aliases=aliases)
                result.append('ok')
            except ValueError:
                result.append('ValueError')
        result.append(exporters.available())
        """
    )
    assert out["result"] == ["ValueError", "ValueError", "ValueError", "ValueError", "ValueError", ["csv", "json", "pdf", "xlsx"]]


def test_unknown_name_lists_registered_plugins():
    out = run(
        """
        import exporters
        exporters.register('ods', 'somewhere:Something')
        try:
            exporters.get('odt')
            result = None
        except KeyError as error:
            result = error.args[0]
        """
    )
    assert out["result"] == "unknown exporter 'odt'; available: csv, json, ods, pdf, xlsx"


def test_plugin_module_imported_first():
    out = run(
        """
        import exporters.pdf_exporter
        import exporters
        exporter = exporters.get('pdf')
        result = [type(exporter) is exporters.pdf_exporter.PdfExporter, exporter.export([{'a': 'x'}]).decode().startswith('%PDF-1.4')]
        """
    )
    assert out["result"] == [True, True]


def test_invalid_target():
    out = run(
        """
        import exporters
        result = []
        for target in ['nocolon', 'module:', ':Class']:
            try:
                exporters.register('x' + str(len(result)), target)
                result.append('ok')
            except ValueError:
                result.append('ValueError')
        """
    )
    assert out["result"] == ["ValueError", "ValueError", "ValueError"]


def test_one_instance_for_many_threads(tmp_path):
    (tmp_path / "slowexport.py").write_text(
        "import time\n"
        "created = []\n"
        "class SlowExporter:\n"
        "    def __init__(self):\n"
        "        time.sleep(0.3)\n"
        "        created.append(self)\n",
        encoding="utf-8",
    )
    out = run(
        """
        import threading
        import exporters
        exporters.register('slow', 'slowexport:SlowExporter')
        seen = []
        threads = [threading.Thread(target=lambda: seen.append(exporters.get('slow'))) for _ in range(8)]
        for thread in threads:
            thread.start()
        for thread in threads:
            thread.join()
        import slowexport
        result = [len(slowexport.created), len({id(item) for item in seen}), len(seen)]
        """,
        tmp_path,
    )
    assert out["result"] == [1, 1, 8]


def test_failed_load_is_reported_and_retried(tmp_path):
    (tmp_path / "flaky.py").write_text(
        "broken = True\n"
        "class FlakyExporter:\n"
        "    def __init__(self):\n"
        "        if broken:\n"
        "            raise RuntimeError('printer offline')\n",
        encoding="utf-8",
    )
    out = run(
        """
        import exporters
        exporters.register('flaky', 'flaky:FlakyExporter')
        exporters.register('missing', 'no_such_module_here:Nothing')
        result = []
        for name in ['flaky', 'missing']:
            try:
                exporters.get(name)
            except exporters.ExporterError as error:
                result.append(type(error.__cause__).__name__)
        import flaky
        flaky.broken = False
        result.append(type(exporters.get('flaky')).__name__)
        result.append(issubclass(exporters.ExporterError, Exception))
        """,
        tmp_path,
    )
    assert out["result"] == ["RuntimeError", "ModuleNotFoundError", "FlakyExporter", True]


def test_no_decorator_registration_left():
    for path in (ROOT / "exporters").glob("*.py"):
        assert "@register" not in path.read_text(encoding="utf-8"), path.name
