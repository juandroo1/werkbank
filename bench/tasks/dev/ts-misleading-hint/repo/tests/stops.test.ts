import { test } from "node:test";
import assert from "node:assert/strict";

import { stopList } from "../src/stops.ts";

test("sorts by name", () => {
  const list = stopList([
    { id: "2", name: "Zytglogge" },
    { id: "1", name: "Bärenpark" },
  ]);
  assert.deepEqual(
    list.map((stop) => stop.id),
    ["1", "2"],
  );
});

test("removes exact duplicates", () => {
  assert.deepEqual(
    stopList([
      { id: "1", name: "Kursaal" },
      { id: "1", name: "Kursaal" },
    ]),
    [{ id: "1", name: "Kursaal" }],
  );
});
