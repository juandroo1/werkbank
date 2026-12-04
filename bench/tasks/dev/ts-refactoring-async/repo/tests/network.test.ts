import { test } from "node:test";
import assert from "node:assert/strict";

import { type Network, loadNetwork } from "../src/network.ts";
import type { CallbackSource } from "../src/source.ts";

export const files: Record<string, string> = {
  "stops.csv": "id;name\nZYT;Zytglogge\nBHF;Bern Bahnhof\nWAN;Wankdorf Bahnhof\nWOR;Worb Dorf\n",
  "lines.csv": "id;name\n9;Wankdorf - Wabern\n6;Fischermätteli - Worb\n",
  "line-9.csv": "stop\nWAN\nZYT\nBHF\n",
  "line-6.csv": "stop\nBHF\nZYT\nWOR\n",
};

function source(contents: Record<string, string>): CallbackSource {
  return {
    read(name, done) {
      setImmediate(() => {
        if (name in contents) {
          done(null, contents[name]);
        } else {
          done(new Error(`not found: ${name}`));
        }
      });
    },
  };
}

function load(contents: Record<string, string>): Promise<{ error: Error | null; network?: Network; calls: number }> {
  return new Promise((resolve) => {
    let calls = 0;
    let result: { error: Error | null; network?: Network } = { error: null };
    loadNetwork(source(contents), (error, network) => {
      calls++;
      result = { error, network };
    });
    setTimeout(() => resolve({ ...result, calls }), 50);
  });
}

test("loads stops and lines in order", async () => {
  const { error, network, calls } = await load(files);
  assert.equal(error, null);
  assert.equal(calls, 1);
  assert.equal(network?.stops.get("ZYT")?.name, "Zytglogge");
  assert.deepEqual(network?.lines.map((line) => [line.id, line.stops]), [
    ["9", ["WAN", "ZYT", "BHF"]],
    ["6", ["BHF", "ZYT", "WOR"]],
  ]);
});

test("a missing file is an error", async () => {
  const { "line-6.csv": _, ...rest } = files;
  const { error, calls } = await load(rest);
  assert.equal(error?.message, "not found: line-6.csv");
  assert.equal(calls, 1);
});

test("an unknown stop is an error", async () => {
  const { error, calls } = await load({ ...files, "line-9.csv": "stop\nWAN\nXXX\n" });
  assert.equal(error?.message, "line-9.csv: unknown stop XXX");
  assert.equal(calls, 1);
});

test("a malformed file is an error", async () => {
  const { error } = await load({ ...files, "stops.csv": "id;name\nZYT\n" });
  assert.equal(error?.message, "stops.csv: line 2: expected 2 fields, got 1");
});
