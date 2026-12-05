import { daysInMonth, parseDate } from "./calendar.ts";

export interface Booking {
  date: string;
  hours: number;
}

/**
 * Court occupancy per month in percent, rounded to one decimal: booked hours divided by the available hours
 * (days of the month × courts × hours per day). Keys are "YYYY-MM", in ascending order; only months with bookings.
 */
export function occupancyByMonth(bookings: readonly Booking[], courts: number, hoursPerDay: number): Map<string, number> {
  const hours = new Map<string, number>();
  for (const booking of bookings) {
    const date = parseDate(booking.date);
    const key = `${date.year}-${String(date.month).padStart(2, "0")}`;
    hours.set(key, (hours.get(key) ?? 0) + booking.hours);
  }
  const result = new Map<string, number>();
  for (const key of [...hours.keys()].sort()) {
    const [year, month] = key.split("-").map(Number);
    const available = daysInMonth(year, month) * courts * hoursPerDay;
    result.set(key, Math.round((hours.get(key)! / available) * 1000) / 10);
  }
  return result;
}
