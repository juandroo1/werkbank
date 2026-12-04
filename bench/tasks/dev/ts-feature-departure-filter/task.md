# Filter the departure board by line and time

The kiosk at Bern Bahnhof should be able to show only one line, or only the departures in a time window. Add a
function `filterDepartures` in a new file `src/filter.ts`:

```ts
export interface DepartureFilter {
  line?: string;
  from?: string; // "HH:MM"
  to?: string;   // "HH:MM"
}

export function filterDepartures(list: readonly Departure[], filter: DepartureFilter): Departure[];
```

`Departure` is the type in `src/departures.ts`. Rules:

- `line` matches the line of a departure ignoring case and leading or trailing spaces (`" 6 "` matches `"6"`,
  `"s1"` matches `"S1"`).
- `from` and `to` are inclusive. If `from` is later than `to`, the window goes over midnight: `from: "23:30"` and
  `to: "00:30"` keeps `23:45` and `00:10`, but not `12:00`.
- Only `from` keeps departures from that time until `23:59`, only `to` from `00:00` until `to`.
- A field that is missing (or `undefined`) does not restrict the result. An empty filter returns all departures.
- A time that is not a valid `"HH:MM"` (two digits each, `00:00` to `23:59`) throws a `RangeError`, also if the
  list is empty.
- The result keeps the order of `list`; `list` itself is not changed.

Tests run with `tsc -p . && node --test`.
