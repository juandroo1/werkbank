# The stop export misses stops

The nightly export of all stops has fewer stops than the API reports: with a page size of 50, the API says 1203
stops, the export has 1179. Also, the progress bar of the export shows one page too many when the number of stops
is a multiple of the page size.

Fix `src/paging.ts`. Keep the interface:

- `fetchAll(fetchPage, limit)` fetches pages with `fetchPage(offset, limit)` (offset counts items, starting at 0)
  until a page has fewer than `limit` items, and returns all items in order.
- `pageCount(total, limit)` is the number of pages for `total` items.
- A `limit` below 1 throws a `RangeError`, in both functions; so does a negative `total`.

Tests run with `tsc -p . && node --test`.
