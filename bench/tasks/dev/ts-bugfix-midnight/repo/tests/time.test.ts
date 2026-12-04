import { test } from "node:test";
import assert from "node:assert/strict";

import { minutesUntil, parseTime } from "../src/time.ts";
import { nextDepartures } from "../src/departures.ts";

test("parses times", () => {
  assert.equal(parseTime("00:00"), 0);
  assert.equal(parseTime("13:45"), 825);
});

test("rejects invalid times", () => {
  assert.throws(() => parseTime("24:00"));
  assert.throws(() => parseTime("7:05"));
});

test("minutes until a later departure", () => {
  assert.equal(minutesUntil("08:15", "08:03"), 12);
});

test("next departures during the day", () => {
  const timetable = [
    { line: 6, destination: "Worb Dorf", time: "08:20" },
    { line: 9, destination: "Wabern", time: "08:05" },
    { line: 7, destination: "Bümpliz", time: "07:58" },
  ];
  assert.deepEqual(
    nextDepartures(timetable, "08:00", 2).map((departure) => [departure.line, departure.inMinutes]),
    [
      [9, 5],
      [6, 20],
    ],
  );
});
