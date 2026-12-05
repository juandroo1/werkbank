# Departure board shows old times after a delay update

When the control centre reports a delay, the board of the stop should show the new time at once. For some stops it
keeps showing the old time until the cache entry expires (10 minutes). It happens for example with
`Bern Wankdorf Bahnhof`, but never with `Zytglogge`.

We suspect the cache in `src/cache.ts`: maybe `invalidate` races with the expiry of the entry. See the FIXME there.

Expected: after `reportDelay`, the next `board` call for the same stop shows the new data. Stop names that differ
only in upper and lower case or in spaces (leading, trailing, several in a row) are the same stop. Keep the
interface of `src/board.ts` and the key format of `stopKey` (lower case words joined by `-`, e.g.
`bern-wankdorf-bahnhof`).

Tests run with `tsc -p . && node --test`.
