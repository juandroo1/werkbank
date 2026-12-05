import type { Stop } from "./data.ts";
import { rank } from "./rank.ts";
import { prefixMatches, type SearchIndex } from "./searchIndex.ts";

/** The stops for the search field of the app, best first. */
export function searchStops(index: SearchIndex, query: string, limit = 10): Stop[] {
  if (query.trim() === "") {
    return [];
  }
  return rank(prefixMatches(index, query))
    .slice(0, limit)
    .map((entry) => entry.stop);
}
