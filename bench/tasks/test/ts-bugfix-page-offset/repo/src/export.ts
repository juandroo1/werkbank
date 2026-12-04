import { type FetchPage, fetchAll, pageCount } from "./paging.ts";

export interface StopRow {
  id: string;
  name: string;
}

/** The export as CSV text, with a header line. */
export async function exportStops(fetchPage: FetchPage<StopRow>, limit = 50): Promise<string> {
  const stops = await fetchAll(fetchPage, limit);
  return ["id;name", ...stops.map((stop) => `${stop.id};${stop.name}`)].join("\n") + "\n";
}

/** Text of the progress bar, e.g. "page 3 of 25". */
export function progress(page: number, total: number, limit = 50): string {
  return `page ${page} of ${pageCount(total, limit)}`;
}
