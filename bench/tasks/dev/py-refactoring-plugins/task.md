# Load export plugins only when they are needed

`import exporters` imports every plugin, because the plugins register themselves with the decorator `@register` when
their module is imported. The PDF plugin builds a large glyph table on import, so every command of our tool pays for it,
even if it only exports CSV. Third-party plugins have the same problem.

Change the plugin registry so that plugins are loaded lazily:

- `import exporters` and `exporters.available()` import no plugin module (`exporters.csv_exporter`,
  `exporters.json_exporter`, `exporters.pdf_exporter`, `exporters.xlsx_exporter`) and not `exporters._fonts`.
- `exporters.get(name)` imports only the module of that one plugin, at the first call for it.
- Registration no longer needs an import: `exporters.register(name, target, aliases=())` registers a plugin by name,
  where `target` is `"module:ClassName"`, e.g. `register("md", "mdexport:MarkdownExporter", aliases=("markdown",))`.
  The class is imported at the first `get`. The decorator form of `register` goes away; the built-in plugins are
  registered the same way as third-party ones.
- As before: `available()` returns the sorted names without aliases (including plugins registered later);
  `get(name)` accepts names and aliases and returns the same instance on every call; an unknown name raises `KeyError`
  with the message `unknown exporter '<name>'; available: <names, comma-separated>`; registering a name or alias that is
  already taken (as a name or as an alias) raises `ValueError`.
- `register` raises `ValueError` if `target` is not of the form `"module:ClassName"`.
- `get` may be called from several threads at the same time; each plugin is still created only once, and all callers
  get the same instance.
- If importing the plugin or creating its instance fails, `get` raises `exporters.ExporterError` (a new exception class)
  with the original exception as its cause (`raise ... from error`). Nothing is cached in that case: the next `get` for
  that name tries again.
- Importing a plugin module directly, e.g. `import exporters.pdf_exporter` as the very first import, still works, and
  `get` then uses that class.

The exports themselves do not change. The tests in `tests/` must keep passing.
