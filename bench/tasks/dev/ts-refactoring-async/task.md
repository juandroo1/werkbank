# Move the network loader from callbacks to promises

`loadNetwork` in `src/network.ts` reads the stop and line files through nested callbacks. New code uses
`async`/`await`, and the loader is slow because it reads the files of the lines one after the other. Please refactor:

- In `src/source.ts`, add `export interface Source { read(name: string): Promise<string> }` and
  `export function fromCallbackSource(source: CallbackSource): Source`, which wraps a callback source: the promise
  resolves with the text or rejects with the error that the callback source reported.
- In `src/network.ts`, add `export async function loadNetworkAsync(source: Source): Promise<Network>`. It returns
  the same network as `loadNetwork` and rejects with the same errors (same messages; an error of the source is passed
  on as the same object). After `stops.csv` and `lines.csv`, it reads all `line-<id>.csv` files in parallel. The
  lines stay in the order of `lines.csv`.
- `loadNetwork(source, done)` stays for old callers, but is implemented on top of `loadNetworkAsync`. `done` is
  called exactly once, and always after `loadNetwork` has returned.

The existing tests in `tests/` must keep passing unchanged. Tests run with `tsc -p . && node --test`.
