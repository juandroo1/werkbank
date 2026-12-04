import { test } from "node:test";
import assert from "node:assert/strict";

import { label } from "../src/format.ts";

test("label with platform", () => {
  assert.equal(label({ id: "1", name: "Zytglogge", line: 6, platform: "B" }), "6 Zytglogge, platform B");
});

test("label without platform", () => {
  assert.equal(label({ id: "2", name: "Bern Bahnhof", line: 9 }), "9 Bern Bahnhof");
});
