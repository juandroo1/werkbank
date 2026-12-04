import type { IndexedStop } from "./searchIndex.ts";

/** Stops with more lines first, then by name. */
export function rank(matches: readonly IndexedStop[]): IndexedStop[] {
  return [...matches].sort(
    (a, b) => b.stop.lines.length - a.stop.lines.length || a.key.localeCompare(b.key) || a.stop.id.localeCompare(b.stop.id),
  );
}
