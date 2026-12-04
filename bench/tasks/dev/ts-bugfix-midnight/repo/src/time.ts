// Times of day as "HH:MM", as the timetable export writes them.

export function parseTime(text: string): number {
  const match = /^(\d{2}):(\d{2})$/.exec(text);
  if (!match) {
    throw new Error(`invalid time: ${text}`);
  }
  const hours = Number(match[1]);
  const minutes = Number(match[2]);
  if (hours > 23 || minutes > 59) {
    throw new Error(`invalid time: ${text}`);
  }
  return hours * 60 + minutes;
}

/** Minutes from `now` until `departure`. */
export function minutesUntil(departure: string, now: string): number {
  return parseTime(departure) - parseTime(now);
}
