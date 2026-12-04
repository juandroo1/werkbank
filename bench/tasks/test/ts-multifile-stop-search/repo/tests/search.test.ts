import { test } from "node:test";
import assert from "node:assert/strict";

import { searchStops } from "../src/api.ts";
import { loadStops } from "../src/data.ts";
import { buildIndex } from "../src/searchIndex.ts";

const stops = loadStops(new URL("../data/stops.json", import.meta.url));
const index = buildIndex(stops);

test("the stop list loads", () => {
  assert.equal(stops.length, 1900);
});

test("a prefix of the name finds the stop", () => {
  const names = searchStops(index, "Bern, Zytgl").map((stop) => stop.name);
  assert.deepEqual(names, ["Bern, Zytglogge"]);
});

test("case does not matter", () => {
  assert.deepEqual(
    searchStops(index, "zytglogge").map((stop) => stop.name),
    searchStops(index, "ZYTGLOGGE").map((stop) => stop.name),
  );
});

test("an empty query finds nothing", () => {
  assert.deepEqual(searchStops(index, "   "), []);
});

test("results are limited", () => {
  assert.equal(searchStops(index, "Köniz", 5).length, 5);
});
