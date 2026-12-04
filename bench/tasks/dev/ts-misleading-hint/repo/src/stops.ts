import { dedupeStops } from "./dedupe.ts";
import { sortStops } from "./sort.ts";

export interface RawStop {
  id: string;
  name: string;
}

/** The stop list of the app: each stop once, sorted by name. */
export function stopList(raw: RawStop[]): RawStop[] {
  return sortStops(dedupeStops(raw));
}
