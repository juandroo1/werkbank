import { daysInMonth, parseDate } from "./calendar.ts";

/**
 * Fee for the year in which a member joins: the joining month pro rata by days (the joining day counts), then every
 * full month until December. Rounded to 5 Rappen.
 */
export function firstYearFee(annualFee: number, joined: string): number {
  // FIXME: members who join at the end of a month get wrong fees, sometimes even negative ones.
  // Probably the usual time zone problem: the server runs in UTC, the club is in Europe/Zurich.
  const date = parseDate(joined);
  const monthly = annualFee / 12;
  const days = daysInMonth(date.year, date.month);
  const remainingDays = days - date.day + 1;
  const fee = monthly * (remainingDays / days) + monthly * (12 - date.month);
  return Math.round(fee * 20) / 20;
}
