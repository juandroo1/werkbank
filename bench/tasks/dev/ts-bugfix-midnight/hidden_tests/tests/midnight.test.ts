import { test } from "node:test";
import assert from "node:assert/strict";

import { minutesUntil } from "../src/time.ts";
import { nextDepartures } from "../src/departures.ts";

test("a departure after midnight is minutes away, not a day ago", () => {
  assert.equal(minutesUntil("00:05", "23:50"), 15);
});

test("a departure that just left is the one tomorrow", () => {
  assert.equal(minutesUntil("08:14", "08:15"), 1439);
});

test("a departure now is 0 minutes away", () => {
  assert.equal(minutesUntil("23:59", "23:59"), 0);
});

test("the board shows departures after midnight in order", () => {
  const timetable = [
    { line: 6, destination: "Worb Dorf", time: "00:05" },
    { line: 9, destination: "Wabern", time: "23:55" },
    { line: 7, destination: "Bümpliz", time: "00:20" },
    { line: 8, destination: "Saali", time: "23:40" },
  ];
  assert.deepEqual(
    nextDepartures(timetable, "23:50", 3).map((departure) => [departure.line, departure.inMinutes]),
    [
      [9, 5],
      [6, 15],
      [7, 30],
    ],
  );
});
