import { test } from "node:test";
import assert from "node:assert/strict";

import { TtlCache } from "../src/cache.ts";

function clock() {
  let time = 1_000;
  return { now: () => time, advance: (ms: number) => (time += ms) };
}

test("get and set", () => {
  const cache = new TtlCache<string, number>({ capacity: 2, ttlMs: 100 });
  cache.set("a", 1);
  assert.equal(cache.get("a"), 1);
  assert.equal(cache.get("b"), undefined);
});

test("the least recently used entry goes first", () => {
  const time = clock();
  const cache = new TtlCache<string, number>({ capacity: 2, ttlMs: 100, now: time.now });
  cache.set("a", 1);
  cache.set("b", 2);
  cache.get("a");
  cache.set("c", 3);
  assert.deepEqual(cache.keys(), ["a", "c"]);
});

test("an updated entry is recently used", () => {
  const time = clock();
  const cache = new TtlCache<string, number>({ capacity: 2, ttlMs: 100, now: time.now });
  cache.set("a", 1);
  cache.set("b", 2);
  cache.set("a", 10);
  cache.set("c", 3);
  assert.equal(cache.get("a"), 10);
  assert.equal(cache.get("b"), undefined);
});

test("invalid options", () => {
  assert.throws(() => new TtlCache({ capacity: 0, ttlMs: 100 }), RangeError);
});
