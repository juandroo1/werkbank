import { test } from "node:test";
import assert from "node:assert/strict";

import { parseStops } from "../src/parse.ts";

test("parses stops with and without platform", () => {
  assert.deepEqual(parseStops("1,Zytglogge,6,B\n2,Bern Bahnhof,9\n"), [
    { id: "1", name: "Zytglogge", line: 6, platform: "B" },
    { id: "2", name: "Bern Bahnhof", line: 9 },
  ]);
});
