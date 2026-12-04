import { test } from "node:test";
import assert from "node:assert/strict";

import { loadNetwork, toNetwork } from "../src/network.ts";
import { quote } from "../src/quote.ts";

const network = loadNetwork(new URL("../data/network.json", import.meta.url));

// from, to, links, zones, price. The first 4 trips have shortest routes with different numbers of zones; the one
// with the fewest zone changes counts.
const trips: [string, string, number, number, number][] = [
  ["Mattacker Kirche", "Rütibach Schwimmbad", 33, 6, 13.8],
  ["Buchenwil Ost", "Hinterbach", 26, 5, 11.4],
  ["Schlosswil Post", "Feldweid Kirche", 37, 5, 11.4],
  ["Mittelwil", "Buchenhof West", 34, 6, 13.8],
  ["Waldhof Dorf", "Obermoos Schwimmbad", 50, 9, 13.8],
  ["Neumatt Schulhaus", "Moosbühl Friedhof", 20, 4, 9.0],
  ["Rosenbach Süd", "Kleinmatt Post", 40, 7, 13.8],
  ["Oberhubel Schwimmbad", "Moosplatz", 64, 12, 13.8],
  ["Bachweid Schulhaus", "Bergweid Schulhaus", 6, 2, 4.6],
  ["Lindenmatt Nord", "Holzweg Kirche", 52, 10, 13.8],
  ["Grossgasse Post", "Feldhubel Friedhof", 13, 3, 6.8],
  ["Steinmoos Ost", "Brunnenplatz Nord", 46, 8, 13.8],
  ["Kirchfeld Schulhaus", "Schlossstrasse West", 2, 1, 4.6],
  ["Tannenfeld Friedhof", "Oberhubel Schwimmbad", 55, 11, 13.8],
];

for (const [from, to, hops, zones, price] of trips) {
  test(`${from} - ${to}`, () => {
    const result = quote(network, from, to);
    assert.deepEqual([result.hops, result.zones, result.price], [hops, zones, price]);
    const back = quote(network, to, from);
    assert.deepEqual([back.hops, back.zones, back.price], [hops, zones, price]);
  });
}

test("a trip to the same stop has one zone", () => {
  const result = quote(network, "Bern Bahnhof", "bern bahnhof");
  assert.deepEqual([result.hops, result.zones, result.price], [0, 1, 4.6]);
});

test("the route with the fewest zone changes counts", () => {
  const small = toNetwork({
    version: "test",
    stops: [
      { id: "A", name: "Alpha", zone: 100 },
      { id: "B", name: "Beta", zone: 110 },
      { id: "C", name: "Gamma", zone: 120 },
      { id: "D", name: "Delta", zone: 100 },
      { id: "E", name: "Epsilon", zone: 100 },
      { id: "F", name: "Zeta", zone: 130 },
    ],
    links: [
      // A-B-C-E crosses three zones, A-D-C-E stays in zone 100 until C: both have three links
      { from: "A", to: "B", line: "1", minutes: 1 },
      { from: "B", to: "C", line: "1", minutes: 1 },
      { from: "A", to: "D", line: "2", minutes: 9 },
      { from: "D", to: "C", line: "2", minutes: 9 },
      { from: "C", to: "E", line: "3", minutes: 1 },
      // a longer route without zone changes does not count: fewest links first
      { from: "A", to: "F", line: "4", minutes: 1 },
    ],
  });
  const result = quote(small, "Alpha", "Epsilon");
  assert.deepEqual([result.hops, result.zones, result.price], [3, 2, 4.6]);
  assert.equal(quote(small, "Beta", "Delta").zones, 2);
});

test("the fewest links come before the fewest zones", () => {
  const small = toNetwork({
    version: "test",
    stops: [
      { id: "A", name: "Alpha", zone: 100 },
      { id: "B", name: "Beta", zone: 110 },
      { id: "C", name: "Gamma", zone: 100 },
      { id: "D", name: "Delta", zone: 100 },
      { id: "E", name: "Epsilon", zone: 100 },
    ],
    links: [
      { from: "A", to: "B", line: "1", minutes: 1 },
      { from: "B", to: "E", line: "1", minutes: 1 },
      { from: "A", to: "C", line: "2", minutes: 1 },
      { from: "C", to: "D", line: "2", minutes: 1 },
      { from: "D", to: "E", line: "2", minutes: 1 },
    ],
  });
  const result = quote(small, "Alpha", "Epsilon");
  assert.deepEqual([result.hops, result.zones], [2, 2]);
});

test("quotes stay fast on the whole network", () => {
  const start = performance.now();
  for (let i = 0; i < 20; i++) {
    for (const [from, to] of trips) {
      quote(network, from, to);
    }
  }
  assert.ok(performance.now() - start < 10_000);
});

test("the old fields and errors stay", () => {
  const result = quote(network, "Bern Bahnhof", trips[0][0]);
  assert.equal(result.from.id, "BE0000");
  assert.equal(result.to.name, trips[0][0]);
  assert.throws(() => quote(network, "Bern Bahnhof", "Atlantis"), { message: "unknown stop: Atlantis" });
});
