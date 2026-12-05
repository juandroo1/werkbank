import { test } from "node:test";
import assert from "node:assert/strict";

import { formatDeparture, sortByTime, toMinutes } from "../src/departures.ts";

test("toMinutes reads HH:MM", () => {
  assert.equal(toMinutes("00:00"), 0);
  assert.equal(toMinutes("12:04"), 724);
  assert.ok(Number.isNaN(toMinutes("24:00")));
  assert.ok(Number.isNaN(toMinutes("7:05")));
});

test("sortByTime keeps equal times in order", () => {
  const list = [
    { line: "6", destination: "Worb Dorf", time: "12:10" },
    { line: "9", destination: "Wankdorf Bahnhof", time: "12:04" },
    { line: "7", destination: "Bümpliz", time: "12:10" },
  ];
  assert.deepEqual(sortByTime(list).map((d) => d.line), ["9", "6", "7"]);
});

test("formatDeparture", () => {
  assert.equal(
    formatDeparture({ line: "6", destination: "Fischermätteli", time: "12:04", platform: "B" }),
    "6   Fischermätteli      12:04  B",
  );
});
