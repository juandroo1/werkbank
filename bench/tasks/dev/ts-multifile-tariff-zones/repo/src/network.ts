import { readFileSync } from "node:fs";

export interface Stop {
  id: string;
  name: string;
  /** Libero tariff zone, e.g. 100 for the city centre. */
  zone: number;
}

/** A direct connection between two neighbouring stops; it can be used in both directions. */
export interface Link {
  from: string;
  to: string;
  line: string;
  minutes: number;
}

export interface Network {
  version: string;
  stops: Map<string, Stop>;
  links: Link[];
}

interface NetworkFile {
  version: string;
  stops: Stop[];
  links: Link[];
}

/** Checks the parsed file and builds the network. Throws for duplicate stops and links to unknown stops. */
export function toNetwork(file: NetworkFile): Network {
  const stops = new Map<string, Stop>();
  for (const stop of file.stops) {
    if (stops.has(stop.id)) {
      throw new Error(`duplicate stop ${stop.id}`);
    }
    if (!Number.isInteger(stop.zone)) {
      throw new Error(`stop ${stop.id} has no zone`);
    }
    stops.set(stop.id, stop);
  }
  for (const link of file.links) {
    for (const id of [link.from, link.to]) {
      if (!stops.has(id)) {
        throw new Error(`link of line ${link.line} to unknown stop ${id}`);
      }
    }
  }
  return { version: file.version, stops, links: file.links };
}

/** Loads the network from a JSON file like data/network.json. */
export function loadNetwork(path: string | URL): Network {
  return toNetwork(JSON.parse(readFileSync(path, "utf8")) as NetworkFile);
}
