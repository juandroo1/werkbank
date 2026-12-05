import { test } from "node:test";
import assert from "node:assert/strict";

import { firstYearFee } from "../src/billing.ts";
import { daysInMonth, isLeapYear, parseDate } from "../src/calendar.ts";
import { occupancyByMonth } from "../src/occupancy.ts";

test("days in every month", () => {
  assert.deepEqual(
    Array.from({ length: 12 }, (_, i) => daysInMonth(2026, i + 1)),
    [31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31],
  );
  assert.equal(daysInMonth(2024, 2), 29);
  assert.equal(daysInMonth(2000, 2), 29);
  assert.equal(daysInMonth(2100, 2), 28);
  assert.equal(isLeapYear(2100), false);
});

test("real dates only", () => {
  assert.deepEqual(parseDate("2026-03-31"), { year: 2026, month: 3, day: 31 });
  assert.deepEqual(parseDate("2024-02-29"), { year: 2024, month: 2, day: 29 });
  assert.deepEqual(parseDate("2026-12-31"), { year: 2026, month: 12, day: 31 });
  for (const text of ["2026-02-29", "2026-02-30", "2026-04-31", "2026-06-31", "2026-13-01", "2026-00-10", "2026-01-00", "2026-3-01"]) {
    assert.throws(() => parseDate(text), RangeError, text);
  }
});

test("first-year fees", () => {
  const cases: [number, string, number][] = [
    [380, "2026-01-31", 349.35],
    [380, "2026-02-28", 317.8],
    [380, "2024-02-29", 317.75],
    [150, "2024-02-15", 131.45],
    [372, "2026-03-31", 280],
    [380, "2026-04-30", 254.4],
    [380, "2026-05-31", 222.7],
    [150, "2026-06-30", 75.4],
    [380, "2026-09-15", 111.9],
    [380, "2026-12-31", 1],
  ];
  for (const [fee, joined, expected] of cases) {
    assert.equal(firstYearFee(fee, joined), expected, joined);
  }
});

test("occupancy per month", () => {
  const bookings = [
    { date: "2026-02-03", hours: 30 },
    { date: "2026-03-31", hours: 100 },
    { date: "2026-02-28", hours: 26 },
    { date: "2024-02-29", hours: 203 },
    { date: "2026-04-30", hours: 90 },
  ];
  assert.deepEqual(
    occupancyByMonth(bookings, 2, 14),
    new Map([
      ["2024-02", 25],
      ["2026-02", 7.1],
      ["2026-03", 11.5],
      ["2026-04", 10.7],
    ]),
  );
});
