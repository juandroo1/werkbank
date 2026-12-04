import type { Stop } from "./stop.ts";

/** Groups stops by line, lines in ascending order, stops in the order given. */
export function byLine(stops: Stop[]): Map<number, Stop[]> {
  const groups = new Map<number, Stop[]>();
  for (const stop of [...stops].sort((a, b) => a.lineNo - b.lineNo)) {
    const group = groups.get(stop.lineNo) ?? [];
    group.push(stop);
    groups.set(stop.lineNo, group);
  }
  return groups;
}
