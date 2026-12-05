# Tests fail after a merge

Two branches were merged into `main`, and the merge left conflict markers in the code. `pytest` no longer even
starts. Please resolve the conflicts so that **both** changes are kept:

- Branch `rename-departure` renamed the field `dep_time` of `Departure` to `departure` everywhere.
- Branch `platforms` added an optional `platform: str | None = None` as the last field of `Departure`. The board
  shows it as `Gleis 3` at the end of the line when it is set, and `filter_platform(departures, platform)` returns
  the departures from one platform.

`CHANGELOG.md` describes both changes. Do not add new behaviour. The existing tests in `tests/` must pass.
