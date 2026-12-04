import { minutesUntil } from "./time.ts";

export interface Departure {
  line: number;
  destination: string;
  time: string;
}

/** The next `count` departures after `now`, soonest first, with the minutes until each. */
export function nextDepartures(timetable: Departure[], now: string, count: number): Array<Departure & { inMinutes: number }> {
  return timetable
    .map((departure) => ({ ...departure, inMinutes: minutesUntil(departure.time, now) }))
    .filter((departure) => departure.inMinutes >= 0)
    .sort((a, b) => a.inMinutes - b.inMinutes)
    .slice(0, count);
}
