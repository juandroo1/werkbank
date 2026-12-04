import type { Stop } from "./stop.ts";

/** Parses the CSV export of the stop list: `id,name,line[,platform]`, one stop per row. */
export function parseStops(csv: string): Stop[] {
  return csv
    .split("\n")
    .map((row) => row.trim())
    .filter((row) => row.length > 0)
    .map((row) => {
      const [id, name, line, platform] = row.split(",");
      const stop: Stop = { id, name, lineNo: Number(line) };
      if (platform) {
        stop.platform = platform;
      }
      return stop;
    });
}
