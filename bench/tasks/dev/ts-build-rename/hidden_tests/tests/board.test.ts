import { test } from "node:test";
import assert from "node:assert/strict";

import { byLine } from "../src/board.ts";
import { label } from "../src/format.ts";
import { parseStops } from "../src/parse.ts";
import type { Stop } from "../src/stop.ts";

test("groups stops by line in ascending order", () => {
  const stops: Stop[] = [
    { id: "1", name: "Zytglogge", line: 9 },
    { id: "2", name: "Bern Bahnhof", line: 6 },
    { id: "3", name: "Kursaal", line: 9 },
  ];
  const groups = byLine(stops);
  assert.deepEqual([...groups.keys()], [6, 9]);
  assert.deepEqual(groups.get(9)?.map((stop) => stop.name), ["Zytglogge", "Kursaal"]);
});

test("the board reads the parsed stop list", () => {
  const groups = byLine(parseStops("1,Zytglogge,6\n2,Kursaal,9\n3,Bern Bahnhof,6\n"));
  assert.deepEqual(groups.get(6)?.map(label), ["6 Zytglogge", "6 Bern Bahnhof"]);
});
