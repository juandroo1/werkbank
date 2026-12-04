# Show the 95th percentile of the response time per endpoint

Since release 2026.11 the API writes the response time at the end of every log line (`rt=0.084`, see
`docs/FORMAT.md`). logtool ignores it so far. Operations wants to see the slow endpoints in the report.

Please add the 95th percentile of the response time per endpoint:

- `logtool.parser.Request` gets a last field `duration_ms: float | None = None`: the response time in milliseconds
  (`rt=0.084` gives `84.0`). Lines without `rt=` and lines with `rt=-` have `None`. Lines without `rt=` are still
  valid lines and must not be skipped.
- `logtool.aggregate.EndpointStats` gets a last field `p95_ms: float | None = None`: the 95th percentile of the
  durations of the endpoint by the nearest-rank method (sort the n durations, take the one at rank `ceil(0.95 * n)`,
  counting from 1). Requests without duration are left out; with no durations at all it is `None`.
- The report gets a column `p95 ms` after `Error %`, with one decimal place, or `-` without a value.
- `--sort p95` sorts by `p95_ms`, highest first; endpoints without a value come last; ties by endpoint name.

All other output stays the same. The existing tests in `tests/` must keep passing.
