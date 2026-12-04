import type { Network, Stop } from "./network.ts";

/** Lower case without accents and with single spaces, so that "bern  BAHNHOF" finds "Bern Bahnhof". */
export function normalizeName(name: string): string {
  return name
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .toLowerCase()
    .trim()
    .replace(/\s+/g, " ");
}

/** The stop with this name, ignoring case, accents and extra spaces. */
export function findStop(network: Network, name: string): Stop | undefined {
  const wanted = normalizeName(name);
  for (const stop of network.stops.values()) {
    if (normalizeName(stop.name) === wanted) {
      return stop;
    }
  }
  return undefined;
}
