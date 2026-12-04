# Member import from the new club software fails

Since the club switched to the new administration software, importing its member export gives garbage: every member
ends up with the whole line in `name` and the other fields empty, or the import stops with a `ValueError`. The old
export still works.

The new software writes UTF-8 with a byte order mark, the old one Windows-1252, so it is probably an encoding problem
in `importer.py`. A sample of the new export is in `samples/new-export.csv`.

The format is described in the docstring of `importer.py`. Fix the import so that both exports work, and keep the
interface `import_members(data: bytes) -> list[Member]`. The existing tests in `tests/` must keep passing.
