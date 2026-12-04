import type { Stop } from "./data.ts";
import { normalize } from "./normalize.ts";

export interface IndexedStop {
  stop: Stop;
  /** The normalized name. */
  key: string;
}

export interface SearchIndex {
  entries: IndexedStop[];
}

export function buildIndex(stops: readonly Stop[]): SearchIndex {
  return { entries: stops.map((stop) => ({ stop, key: normalize(stop.name) })) };
}

/** Stops whose normalized name starts with the normalized query. */
export function prefixMatches(index: SearchIndex, query: string): IndexedStop[] {
  const wanted = normalize(query);
  return index.entries.filter((entry) => entry.key.startsWith(wanted));
}
