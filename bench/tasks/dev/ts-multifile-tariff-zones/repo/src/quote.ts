import { buildGraph, type Graph, shortestHops } from "./graph.ts";
import { findStop } from "./names.ts";
import type { Network, Stop } from "./network.ts";

export interface Quote {
  from: Stop;
  to: Stop;
  /** Number of links on the route. */
  hops: number;
}

const graphs = new WeakMap<Network, Graph>();

function graphOf(network: Network): Graph {
  let graph = graphs.get(network);
  if (graph === undefined) {
    graph = buildGraph(network);
    graphs.set(network, graph);
  }
  return graph;
}

/** A quote for a trip between two stops given by name. */
export function quote(network: Network, fromName: string, toName: string): Quote {
  const from = findStop(network, fromName);
  if (from === undefined) {
    throw new Error(`unknown stop: ${fromName}`);
  }
  const to = findStop(network, toName);
  if (to === undefined) {
    throw new Error(`unknown stop: ${toName}`);
  }
  const hops = shortestHops(graphOf(network), from.id, to.id);
  if (hops === undefined) {
    throw new Error(`no connection: ${from.name} - ${to.name}`);
  }
  return { from, to, hops };
}
