import { test } from "node:test";
import assert from "node:assert/strict";

import type { Departure } from "../src/departures.ts";
import { filterDepartures } from "../src/filter.ts";

const board: Departure[] = [
  { line: "6", destination: "Worb Dorf", time: "23:45", platform: "A" },
  { line: "S1", destination: "Thun", time: "00:10" },
  { line: "9", destination: "Wabern", time: "12:00" },
  { line: "6", destination: "Fischermätteli", time: "00:30" },
  { line: "6 ", destination: "Worb Dorf", time: "23:30" },
  { line: "9", destination: "Wankdorf Bahnhof", time: "23:29" },
  { line: "s1", destination: "Fribourg", time: "06:00" },
];

const times = (list: Departure[]) => list.map((d) => d.time);

test("an empty filter returns every departure in order", () => {
  assert.deepEqual(filterDepartures(board, {}), board);
  assert.notEqual(filterDepartures(board, {}), board);
});

test("line ignores case and surrounding spaces", () => {
  assert.deepEqual(times(filterDepartures(board, { line: " 6 " })), ["23:45", "00:30", "23:30"]);
  assert.deepEqual(times(filterDepartures(board, { line: "S1" })), ["00:10", "06:00"]);
  assert.deepEqual(filterDepartures(board, { line: "10" }), []);
});

test("a window inside one day is inclusive", () => {
  assert.deepEqual(times(filterDepartures(board, { from: "06:00", to: "12:00" })), ["12:00", "06:00"]);
});

test("a window over midnight", () => {
  assert.deepEqual(times(filterDepartures(board, { from: "23:30", to: "00:30" })), ["23:45", "00:10", "00:30", "23:30"]);
});

test("only from or only to", () => {
  assert.deepEqual(times(filterDepartures(board, { from: "23:30" })), ["23:45", "23:30"]);
  assert.deepEqual(times(filterDepartures(board, { to: "00:10" })), ["00:10"]);
});

test("line and window together", () => {
  assert.deepEqual(times(filterDepartures(board, { line: "6", from: "23:31", to: "00:29" })), ["23:45"]);
});

test("undefined fields do not restrict", () => {
  assert.equal(filterDepartures(board, { line: undefined, from: undefined, to: undefined }).length, board.length);
});

test("invalid times throw a RangeError, also for an empty list", () => {
  for (const time of ["24:00", "7:05", "12:60", "", "12:5", "1200", "ab:cd"]) {
    assert.throws(() => filterDepartures([], { from: time }), RangeError, time);
    assert.throws(() => filterDepartures(board, { to: time }), RangeError, time);
  }
});

test("the list is not changed", () => {
  const copy = structuredClone(board);
  filterDepartures(board, { line: "9", from: "23:00", to: "01:00" });
  assert.deepEqual(board, copy);
});

test("the same time as from and to keeps exactly that minute", () => {
  assert.deepEqual(times(filterDepartures(board, { from: "00:10", to: "00:10" })), ["00:10"]);
});
