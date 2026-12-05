import type { Network } from "./network.ts";

/** Neighbours of each stop; links are used in both directions. */
export type Graph = Map<string, string[]>;

export function buildGraph(network: Network): Graph {
  const graph: Graph = new Map();
  for (const id of network.stops.keys()) {
    graph.set(id, []);
  }
  for (const link of network.links) {
    graph.get(link.from)!.push(link.to);
    graph.get(link.to)!.push(link.from);
  }
  for (const neighbours of graph.values()) {
    neighbours.sort();
  }
  return graph;
}

/** The smallest number of links between two stops (breadth-first search), or undefined without a connection. */
export function shortestHops(graph: Graph, from: string, to: string): number | undefined {
  if (from === to) {
    return 0;
  }
  const seen = new Set([from]);
  let frontier = [from];
  let hops = 0;
  while (frontier.length > 0) {
    hops++;
    const next: string[] = [];
    for (const id of frontier) {
      for (const neighbour of graph.get(id) ?? []) {
        if (neighbour === to) {
          return hops;
        }
        if (!seen.has(neighbour)) {
          seen.add(neighbour);
          next.push(neighbour);
        }
      }
    }
    frontier = next;
  }
  return undefined;
}
