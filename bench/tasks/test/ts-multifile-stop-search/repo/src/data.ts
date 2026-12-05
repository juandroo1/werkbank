import { readFileSync } from "node:fs";

export interface Stop {
  id: string;
  name: string;
  municipality: string;
  /** Lines that serve the stop. */
  lines: string[];
}

/** Loads the stop list, e.g. data/stops.json. */
export function loadStops(path: string | URL): Stop[] {
  const stops = JSON.parse(readFileSync(path, "utf8")) as Stop[];
  const ids = new Set<string>();
  for (const stop of stops) {
    if (ids.has(stop.id)) {
      throw new Error(`duplicate stop id ${stop.id}`);
    }
    ids.add(stop.id);
  }
  return stops;
}
