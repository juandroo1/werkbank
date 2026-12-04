import type { Stop } from "./stop.ts";

/** The label on the board, e.g. "6 Zytglogge, platform B". */
export function label(stop: Stop): string {
  const platform = stop.platform ? `, platform ${stop.platform}` : "";
  return `${stop.lineNo} ${stop.name}${platform}`;
}
