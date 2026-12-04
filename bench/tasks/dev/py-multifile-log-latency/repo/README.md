# logtool

Reports over the access logs of the timetable API: requests and server errors per endpoint.

```
python -m logtool fixtures/access-2026-12-03.log --sort errors --top 10
```

Options: `--sort requests|errors|endpoint`, `--top N` (0 for all rows), `--since 2026-12-04T08:00+01:00`,
`--status 5xx` or `--status 404`, `--method GET`, `--all` to include health checks and static files.

Endpoints group paths: numbers become `{id}`, UUIDs `{uuid}` and stop codes like `CH:8507000` become `{stop}`.

The log format is described in [docs/FORMAT.md](docs/FORMAT.md). Tests run with `pytest`.
