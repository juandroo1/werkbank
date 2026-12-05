import { parseCsv } from "./csv.ts";
import type { Callback, CallbackSource } from "./source.ts";

export interface Stop {
  id: string;
  name: string;
}

export interface Line {
  id: string;
  name: string;
  /** Stop ids in the order the line serves them. */
  stops: string[];
}

export interface Network {
  stops: Map<string, Stop>;
  lines: Line[];
}

/**
 * Loads the network: `stops.csv` (id;name), `lines.csv` (id;name) and for each line `line-<id>.csv` (stop), the
 * stops of the line in order. Every stop of a line must be in `stops.csv`.
 */
export function loadNetwork(source: CallbackSource, done: Callback<Network>): void {
  source.read("stops.csv", (error, stopsText) => {
    if (error) {
      done(error);
      return;
    }
    let stops: Map<string, Stop>;
    try {
      stops = new Map();
      for (const row of parseCsv(stopsText ?? "", "stops.csv", ["id", "name"])) {
        if (stops.has(row.id)) {
          throw new Error(`stops.csv: duplicate stop ${row.id}`);
        }
        stops.set(row.id, { id: row.id, name: row.name });
      }
    } catch (parseError) {
      done(parseError as Error);
      return;
    }
    source.read("lines.csv", (error, linesText) => {
      if (error) {
        done(error);
        return;
      }
      let rows: Record<string, string>[];
      try {
        rows = parseCsv(linesText ?? "", "lines.csv", ["id", "name"]);
      } catch (parseError) {
        done(parseError as Error);
        return;
      }
      const lines: Line[] = [];
      const next = (index: number): void => {
        if (index === rows.length) {
          done(null, { stops, lines });
          return;
        }
        const row = rows[index];
        const file = `line-${row.id}.csv`;
        source.read(file, (error, text) => {
          if (error) {
            done(error);
            return;
          }
          let line: Line;
          try {
            const ids = parseCsv(text ?? "", file, ["stop"]).map((stopRow) => stopRow.stop);
            for (const id of ids) {
              if (!stops.has(id)) {
                throw new Error(`${file}: unknown stop ${id}`);
              }
            }
            line = { id: row.id, name: row.name, stops: ids };
          } catch (parseError) {
            done(parseError as Error);
            return;
          }
          lines.push(line);
          next(index + 1);
        });
      };
      next(0);
    });
  });
}
