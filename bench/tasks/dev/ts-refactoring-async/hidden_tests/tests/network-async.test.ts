import { test } from "node:test";
import assert from "node:assert/strict";

import { loadNetwork, loadNetworkAsync } from "../src/network.ts";
import { type CallbackSource, type Source, fromCallbackSource } from "../src/source.ts";

const files: Record<string, string> = {
  "stops.csv": "id;name\nZYT;Zytglogge\nBHF;Bern Bahnhof\nWAN;Wankdorf Bahnhof\nWOR;Worb Dorf\nWAB;Wabern\n",
  "lines.csv": "id;name\n9;Wankdorf - Wabern\n6;Fischermätteli - Worb\n12;Länggasse - Zentrum Paul Klee\n",
  "line-9.csv": "stop\nWAN\nZYT\nBHF\nWAB\n",
  "line-6.csv": "stop\nBHF\nZYT\nWOR\n",
  "line-12.csv": "stop\nBHF\nZYT\n",
};

/** A promise source that answers the line files in reverse order and records how many reads overlap. */
function slowSource(contents: Record<string, string>) {
  let open = 0;
  const stats = { maxOpen: 0, reads: [] as string[] };
  const source: Source = {
    async read(name) {
      stats.reads.push(name);
      open++;
      stats.maxOpen = Math.max(stats.maxOpen, open);
      const delay = name.startsWith("line-") ? 40 - 10 * Object.keys(contents).indexOf(name) : 1;
      await new Promise((resolve) => setTimeout(resolve, Math.max(delay, 1)));
      open--;
      if (!(name in contents)) {
        throw new Error(`not found: ${name}`);
      }
      return contents[name];
    },
  };
  return { source, stats };
}

test("loadNetworkAsync loads the network with the lines in file order", async () => {
  const { source } = slowSource(files);
  const network = await loadNetworkAsync(source);
  assert.equal(network.stops.size, 5);
  assert.equal(network.stops.get("WAB")?.name, "Wabern");
  assert.deepEqual(
    network.lines.map((line) => [line.id, line.name, line.stops]),
    [
      ["9", "Wankdorf - Wabern", ["WAN", "ZYT", "BHF", "WAB"]],
      ["6", "Fischermätteli - Worb", ["BHF", "ZYT", "WOR"]],
      ["12", "Länggasse - Zentrum Paul Klee", ["BHF", "ZYT"]],
    ],
  );
});

test("the line files are read in parallel", async () => {
  const { source, stats } = slowSource(files);
  await loadNetworkAsync(source);
  assert.deepEqual(stats.reads.slice(0, 2), ["stops.csv", "lines.csv"]);
  assert.equal(stats.maxOpen, 3);
});

test("an error of the source is passed on as the same object", async () => {
  const failure = new Error("disk on fire");
  const source: Source = { read: async (name) => (name === "lines.csv" ? Promise.reject(failure) : files[name]) };
  await assert.rejects(loadNetworkAsync(source), (error) => error === failure);
});

test("errors keep their messages", async () => {
  await assert.rejects(
    loadNetworkAsync(slowSource({ ...files, "line-6.csv": "stop\nBHF\nNOPE\n" }).source),
    { message: "line-6.csv: unknown stop NOPE" },
  );
  await assert.rejects(
    loadNetworkAsync(slowSource({ ...files, "stops.csv": "id;name\nZYT;A\nZYT;B\n" }).source),
    { message: "stops.csv: duplicate stop ZYT" },
  );
  await assert.rejects(loadNetworkAsync(slowSource({ ...files, "lines.csv": "" }).source), {
    message: "lines.csv: empty file",
  });
  const { "line-12.csv": _, ...missing } = files;
  await assert.rejects(loadNetworkAsync(slowSource(missing).source), { message: "not found: line-12.csv" });
});

test("fromCallbackSource resolves and rejects", async () => {
  const failure = new Error("gone");
  const callbacks: CallbackSource = {
    read: (name, done) => (name === "a" ? done(null, "text of a") : done(failure)),
  };
  const source = fromCallbackSource(callbacks);
  assert.equal(await source.read("a"), "text of a");
  await assert.rejects(source.read("b"), (error) => error === failure);
});

test("loadNetwork calls done once and only after it has returned, also with a synchronous source", async () => {
  const sync: CallbackSource = { read: (name, done) => (name in files ? done(null, files[name]) : done(new Error(name))) };
  const events: string[] = [];
  await new Promise<void>((resolve) => {
    loadNetwork(sync, (error, network) => {
      events.push(error ? `error ${error.message}` : `lines ${network?.lines.length}`);
      setTimeout(resolve, 20);
    });
    events.push("returned");
  });
  assert.deepEqual(events, ["returned", "lines 3"]);

  const failures: string[] = [];
  await new Promise<void>((resolve) => {
    loadNetwork({ read: (_name, done) => done(new Error("broken")) }, (error) => {
      failures.push(error?.message ?? "none");
      setTimeout(resolve, 20);
    });
    failures.push("returned");
  });
  assert.deepEqual(failures, ["returned", "broken"]);
});
