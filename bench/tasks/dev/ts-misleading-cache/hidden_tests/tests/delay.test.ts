import { test } from "node:test";
import assert from "node:assert/strict";

import { Board, type Departure, type DepartureFeed } from "../src/board.ts";
import { stopKey } from "../src/keys.ts";

function feed(): DepartureFeed & { delay: number; calls: number } {
  return {
    delay: 0,
    calls: 0,
    departures(): Departure[] {
      this.calls++;
      return [{ line: "6", destination: "Worb Dorf", time: `08:${String(15 + this.delay).padStart(2, "0")}` }];
    },
  };
}

test("stop keys of names with several words", () => {
  assert.equal(stopKey("Bern Wankdorf Bahnhof"), "bern-wankdorf-bahnhof");
  assert.equal(stopKey("  Bern   Wankdorf Bahnhof "), "bern-wankdorf-bahnhof");
  assert.equal(stopKey("bern wankdorf\tbahnhof"), "bern-wankdorf-bahnhof");
  assert.equal(stopKey("Zytglogge"), "zytglogge");
});

test("a delay at a stop with several words refreshes the board", () => {
  const source = feed();
  const board = new Board(source, () => 0);
  assert.equal(board.board("Bern Wankdorf Bahnhof")[0].time, "08:15");
  source.delay = 4;
  board.reportDelay("Bern Wankdorf Bahnhof");
  assert.equal(board.board("Bern Wankdorf Bahnhof")[0].time, "08:19");
});

test("the control centre and the user may spell the stop differently", () => {
  const source = feed();
  const board = new Board(source, () => 0);
  board.board("bern wankdorf bahnhof");
  source.delay = 2;
  board.reportDelay("  Bern  Wankdorf Bahnhof ");
  assert.equal(board.board("Bern Wankdorf Bahnhof")[0].time, "08:17");
  assert.equal(source.calls, 2);
});

test("spellings of the same stop share one cache entry", () => {
  const source = feed();
  const board = new Board(source, () => 0);
  board.board("Bern Wankdorf Bahnhof");
  board.board("BERN WANKDORF  BAHNHOF");
  board.board(" bern wankdorf bahnhof");
  assert.equal(source.calls, 1);
});
