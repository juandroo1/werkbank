import { test } from "node:test";
import assert from "node:assert/strict";

import { Board, type Departure, type DepartureFeed } from "../src/board.ts";
import { TtlCache } from "../src/cache.ts";
import { stopKey } from "../src/keys.ts";

function feed(): DepartureFeed & { calls: string[]; delay: number } {
  return {
    calls: [],
    delay: 0,
    departures(stop: string): Departure[] {
      this.calls.push(stop);
      return [{ line: "9", destination: "Wabern", time: `12:${String(4 + this.delay).padStart(2, "0")}` }];
    },
  };
}

test("the cache expires entries", () => {
  let now = 0;
  const cache = new TtlCache<number>(1000, () => now);
  cache.set("a", 1);
  now = 999;
  assert.equal(cache.get("a"), 1);
  now = 1000;
  assert.equal(cache.get("a"), undefined);
});

test("invalidate removes an entry", () => {
  const cache = new TtlCache<number>(1000, () => 0);
  cache.set("a", 1);
  cache.invalidate("a");
  assert.equal(cache.get("a"), undefined);
});

test("stop keys", () => {
  assert.equal(stopKey("Zytglogge"), "zytglogge");
  assert.equal(stopKey("Bern Bahnhof"), "bern-bahnhof");
});

test("the board caches and a delay refreshes it", () => {
  const source = feed();
  const board = new Board(source, () => 0);
  assert.equal(board.board("Zytglogge")[0].time, "12:04");
  source.delay = 3;
  assert.equal(board.board("Zytglogge")[0].time, "12:04");
  board.reportDelay("Zytglogge");
  assert.equal(board.board("Zytglogge")[0].time, "12:07");
  assert.deepEqual(source.calls, ["Zytglogge", "Zytglogge"]);
});
