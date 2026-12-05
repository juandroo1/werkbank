# Stop search

The search field of the app: `searchStops(index, "zytg")` returns the matching stops, best first.

- `data/stops.json`: all stops of the network with municipality and lines
- `src/data.ts`: loading the stop list
- `src/normalize.ts`: the form in which names and queries are compared
- `src/searchIndex.ts`: the index and the matching
- `src/rank.ts`: the order of the results
- `src/api.ts`: `searchStops`

Tests run with `tsc -p . && node --test`.
