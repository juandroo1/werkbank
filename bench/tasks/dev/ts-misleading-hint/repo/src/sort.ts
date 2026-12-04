import type { RawStop } from "./stops.ts";

// FIXME(2026-10): users see some stops twice in the list. Probably the sort: localeCompare with "de" treats
// "Zytglogge" and "Zytglogge " as different but sorts them next to each other. Switch to a stable sort, or
// compare trimmed names?
export function sortStops(stops: RawStop[]): RawStop[] {
  return [...stops].sort((a, b) => a.name.localeCompare(b.name, "de"));
}
