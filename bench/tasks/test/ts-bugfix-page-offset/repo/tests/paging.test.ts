import { test } from "node:test";
import assert from "node:assert/strict";

import { fetchAll, pageCount } from "../src/paging.ts";
import { exportStops } from "../src/export.ts";

test("a single short page", async () => {
  const items = await fetchAll(async (offset, limit) => ["a", "b", "c"].slice(offset, offset + limit), 10);
  assert.deepEqual(items, ["a", "b", "c"]);
});

test("invalid page sizes", async () => {
  await assert.rejects(fetchAll(async () => [], 0), RangeError);
  assert.throws(() => pageCount(10, 0), RangeError);
  assert.throws(() => pageCount(-1, 10), RangeError);
});

test("page count of a partial last page", () => {
  assert.equal(pageCount(1203, 50), 25);
  assert.equal(pageCount(1, 50), 1);
});

test("export of a few stops", async () => {
  const stops = [
    { id: "8507000", name: "Bern" },
    { id: "8507100", name: "Thun" },
  ];
  assert.equal(await exportStops(async (offset, limit) => stops.slice(offset, offset + limit)), "id;name\n8507000;Bern\n8507100;Thun\n");
});
