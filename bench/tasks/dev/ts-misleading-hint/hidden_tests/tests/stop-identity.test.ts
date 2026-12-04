import { test } from "node:test";
import assert from "node:assert/strict";

import { stopList } from "../src/stops.ts";

test("the same id with another spelling appears once, with the first name", () => {
  const list = stopList([
    { id: "8507000", name: "Zytglogge" },
    { id: "8504100", name: "Bärenpark" },
    { id: "8507000", name: "Zytglogge " },
  ]);
  assert.deepEqual(list, [
    { id: "8504100", name: "Bärenpark" },
    { id: "8507000", name: "Zytglogge" },
  ]);
});

test("different stops with the same name stay", () => {
  const list = stopList([
    { id: "1", name: "Bahnhof" },
    { id: "2", name: "Bahnhof" },
  ]);
  assert.deepEqual(
    list.map((stop) => stop.id),
    ["1", "2"],
  );
});
