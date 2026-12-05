# Change settings with JSON Patch

The admin page sends changes to the club settings as JSON Patch (RFC 6902). Add `src/patch.ts` with:

```ts
import type { Json } from "./pointer.ts";

export type Operation =
  | { op: "add"; path: string; value: Json }
  | { op: "remove"; path: string }
  | { op: "replace"; path: string; value: Json }
  | { op: "move"; from: string; path: string }
  | { op: "copy"; from: string; path: string }
  | { op: "test"; path: string; value: Json };

export class PatchError extends Error {
  readonly index: number; // index of the operation that failed
}

export function applyPatch(document: Json, patch: readonly Operation[]): Json;
```

`applyPatch` applies the operations in order and returns the new document. It follows RFC 6902 and RFC 6901:

- Paths are JSON Pointers: `""` is the whole document, `~1` stands for `/` and `~0` for `~` in a key. A non-empty path
  that does not start with `/` is invalid.
- Array indices are `0`, `1`, … without leading zeros. `-` means "after the last element" and is only valid for `add`
  (and as the target of `move` and `copy`).
- `add`: on an object it sets the member (an existing one is replaced); on an array it inserts at the index, which may be
  equal to the length. `add` with path `""` replaces the whole document.
- `remove` and `replace`: the target must exist. `replace` with path `""` replaces the whole document; `remove` with path
  `""` is an error.
- `move`: removes the value at `from` and adds it at `path`; `from` must exist, and `path` must not be inside `from`
  (moving `/a` to `/a/b` is an error). Moving a value to its own path changes nothing.
- `copy`: adds a copy of the value at `from` at `path`.
- `test`: the value at `path` must be equal to `value`: same type, objects with the same members in any order, arrays
  with equal elements in the same order.
- The parent of a target must exist and be an object or array.

Any error (invalid path, missing target, failed `test`, unknown `op`) throws a `PatchError` with the index of the
operation. The patch is atomic: `applyPatch` never changes `document`, and after an error nothing has changed. The result
shares no objects or arrays with `document` or with the values in `patch`, so changing the result later changes neither.

Tests run with `tsc -p . && node --test`. The tests in `tests/` must keep passing.
