import { test } from "node:test";
import assert from "node:assert/strict";

import { TtlCache } from "../src/cache.ts";

function setup(capacity = 3, ttlMs = 100) {
  let time = 1_000;
  const cache = new TtlCache<string, number>({ capacity, ttlMs, now: () => time });
  return { cache, at: (ms: number) => (time = ms) };
}

test("an entry is valid until just before its lifetime ends", () => {
  const { cache, at } = setup();
  cache.set("a", 1);
  at(1_099);
  assert.equal(cache.get("a"), 1);
  at(1_100);
  assert.equal(cache.get("a"), undefined);
  assert.equal(cache.has("a"), false);
});

test("get does not extend the lifetime, set does", () => {
  const { cache, at } = setup();
  cache.set("a", 1);
  cache.set("b", 2);
  at(1_050);
  assert.equal(cache.get("a"), 1);
  cache.set("b", 20);
  at(1_100);
  assert.equal(cache.get("a"), undefined);
  assert.equal(cache.get("b"), 20);
  at(1_150);
  assert.equal(cache.get("b"), undefined);
});

test("expired entries make room before valid ones", () => {
  const { cache, at } = setup(2);
  cache.set("a", 1);
  at(1_050);
  cache.set("b", 2);
  at(1_060);
  cache.get("a");
  at(1_120);
  cache.set("c", 3);
  assert.equal(cache.get("b"), 2);
  assert.equal(cache.get("c"), 3);
  assert.deepEqual(cache.keys(), ["b", "c"]);
});

test("has does not change the order", () => {
  const { cache } = setup(2);
  cache.set("a", 1);
  cache.set("b", 2);
  assert.equal(cache.has("a"), true);
  cache.set("c", 3);
  assert.equal(cache.has("a"), false);
  assert.deepEqual(cache.keys(), ["b", "c"]);
});

test("size and keys count only valid entries", () => {
  const { cache, at } = setup(5);
  cache.set("a", 1);
  at(1_040);
  cache.set("b", 2);
  cache.set("c", 3);
  cache.get("b");
  assert.equal(cache.size, 3);
  assert.deepEqual(cache.keys(), ["a", "c", "b"]);
  at(1_100);
  assert.equal(cache.size, 2);
  assert.deepEqual(cache.keys(), ["c", "b"]);
  at(1_140);
  assert.equal(cache.size, 0);
  assert.deepEqual(cache.keys(), []);
});

test("delete tells whether a valid entry existed", () => {
  const { cache, at } = setup();
  cache.set("a", 1);
  cache.set("b", 2);
  assert.equal(cache.delete("a"), true);
  assert.equal(cache.delete("a"), false);
  at(1_100);
  assert.equal(cache.delete("b"), false);
  assert.equal(cache.size, 0);
});

test("updating keeps one entry per key", () => {
  const { cache } = setup(2);
  cache.set("a", 1);
  cache.set("a", 2);
  cache.set("a", 3);
  cache.set("b", 4);
  assert.deepEqual(cache.keys(), ["a", "b"]);
  assert.equal(cache.size, 2);
  cache.set("c", 5);
  assert.deepEqual(cache.keys(), ["b", "c"]);
});

test("capacity one", () => {
  const { cache } = setup(1);
  cache.set("a", 1);
  cache.set("b", 2);
  assert.equal(cache.get("a"), undefined);
  assert.equal(cache.get("b"), 2);
  assert.equal(cache.size, 1);
});

test("undefined and null are values like any other", () => {
  let time = 1_000;
  const cache = new TtlCache<string, number | null | undefined>({ capacity: 3, ttlMs: 100, now: () => time });
  cache.set("none", undefined);
  cache.set("null", null);
  cache.set("one", 1);
  assert.equal(cache.has("none"), true);
  assert.equal(cache.has("null"), true);
  assert.equal(cache.get("null"), null);
  assert.equal(cache.size, 3);
  assert.deepEqual(cache.keys(), ["none", "one", "null"]);
  cache.get("none");
  cache.set("two", 2);
  assert.deepEqual(cache.keys(), ["null", "none", "two"]);
  assert.equal(cache.delete("none"), true);
  assert.equal(cache.delete("none"), false);
  time = 1_100;
  assert.equal(cache.has("null"), false);
});

test("capacity must be a whole number", () => {
  for (const capacity of [0, 2.5, Number.NaN, -1]) {
    assert.throws(() => new TtlCache({ capacity, ttlMs: 10 }), RangeError, String(capacity));
  }
  assert.throws(() => new TtlCache({ capacity: 2, ttlMs: 0 }), RangeError);
  assert.doesNotThrow(() => new TtlCache({ capacity: 1, ttlMs: 1 }));
});
