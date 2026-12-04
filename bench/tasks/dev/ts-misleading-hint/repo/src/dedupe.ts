import type { RawStop } from "./stops.ts";

/** Removes stops that appear more than once in the feed; the first entry wins. */
export function dedupeStops(stops: RawStop[]): RawStop[] {
  const seen = new Set<string>();
  const result: RawStop[] = [];
  for (const stop of stops) {
    if (!seen.has(stop.name)) {
      seen.add(stop.name);
      result.push(stop);
    }
  }
  return result;
}
