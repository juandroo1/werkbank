import { test } from "node:test";
import assert from "node:assert/strict";

import { exportStops, progress } from "../src/export.ts";
import { fetchAll, pageCount } from "../src/paging.ts";

function api(total: number) {
  const items = Array.from({ length: total }, (_, i) => i);
  const calls: [number, number][] = [];
  const fetchPage = async (offset: number, limit: number) => {
    calls.push([offset, limit]);
    return items.slice(offset, offset + limit);
  };
  return { items, calls, fetchPage };
}

test("all 1203 stops with pages of 50", async () => {
  const { items, fetchPage, calls } = api(1203);
  assert.deepEqual(await fetchAll(fetchPage, 50), items);
  assert.equal(calls.length, 25);
  assert.deepEqual(calls.slice(0, 3), [[0, 50], [50, 50], [100, 50]]);
});

test("a multiple of the page size needs one empty page at the end", async () => {
  const { items, fetchPage, calls } = api(100);
  assert.deepEqual(await fetchAll(fetchPage, 25), items);
  assert.deepEqual(calls.map(([offset]) => offset), [0, 25, 50, 75, 100]);
});

test("page size 1", async () => {
  const { items, fetchPage } = api(4);
  assert.deepEqual(await fetchAll(fetchPage, 1), items);
});

test("an empty result", async () => {
  const { fetchPage, calls } = api(0);
  assert.deepEqual(await fetchAll(fetchPage, 10), []);
  assert.deepEqual(calls, [[0, 10]]);
});

test("page counts", () => {
  assert.equal(pageCount(0, 50), 0);
  assert.equal(pageCount(50, 50), 1);
  assert.equal(pageCount(100, 50), 2);
  assert.equal(pageCount(101, 50), 3);
  assert.equal(pageCount(1203, 50), 25);
  assert.equal(progress(2, 1200), "page 2 of 24");
});

test("invalid arguments", () => {
  assert.throws(() => pageCount(1.5, 10), RangeError);
  assert.throws(() => pageCount(10, 2.5), RangeError);
  assert.throws(() => pageCount(10, -1), RangeError);
});

test("the export has every stop", async () => {
  const stops = Array.from({ length: 1203 }, (_, i) => ({ id: String(8500000 + i), name: `Stop ${i}` }));
  const csv = await exportStops(async (offset, limit) => stops.slice(offset, offset + limit));
  assert.equal(csv.trimEnd().split("\n").length, 1204);
});
