# The nightly jobs run in the wrong order

`executionOrder` in `src/jobs.ts` decides in which order the nightly jobs of the club's server run. The admins
noticed several problems:

- When jobs are listed in a different order in the configuration, they run in a different order (see the failing test
  in `tests/`).
- A job with a high priority sometimes waits behind jobs with a lower priority, although its dependencies are done.
- A typo in the name of a dependency is silently accepted.
- When the configuration contains a cycle, the error message lists jobs that are not part of the cycle.

The intended behaviour is described in the comments of `src/jobs.ts`; it is correct. Fix `executionOrder` so that it
behaves as described, without changing the exported names and types. Tests run with `tsc -p . && node --test`; the
tests in `tests/` must pass.
