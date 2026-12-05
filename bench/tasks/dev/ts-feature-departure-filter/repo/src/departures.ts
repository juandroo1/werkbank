/** A departure on the board of a stop. Times are local, "HH:MM". */
export interface Departure {
  line: string;
  destination: string;
  time: string;
  platform?: string;
}

/** Minutes since midnight of a "HH:MM" time; NaN if the text is not a time. */
export function toMinutes(time: string): number {
  const match = /^(\d{2}):(\d{2})$/.exec(time);
  if (!match) {
    return Number.NaN;
  }
  const hours = Number(match[1]);
  const minutes = Number(match[2]);
  return hours < 24 && minutes < 60 ? hours * 60 + minutes : Number.NaN;
}

/** The departures sorted by time, earliest first; equal times keep their order. */
export function sortByTime(list: readonly Departure[]): Departure[] {
  return [...list].sort((a, b) => toMinutes(a.time) - toMinutes(b.time));
}

/** One line of the board, e.g. "6   Fischermätteli      12:04  B". */
export function formatDeparture(departure: Departure): string {
  const platform = departure.platform ?? "";
  return `${departure.line.padEnd(4)}${departure.destination.padEnd(20)}${departure.time}  ${platform}`.trimEnd();
}
