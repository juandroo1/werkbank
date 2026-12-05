import { test } from "node:test";
import assert from "node:assert/strict";

import { priceForZones } from "../src/fares.ts";
import { loadNetwork, toNetwork } from "../src/network.ts";
import { findStop } from "../src/names.ts";
import { quote } from "../src/quote.ts";

const network = loadNetwork(new URL("../data/network.json", import.meta.url));

test("the network file loads", () => {
  assert.equal(network.version, "2026-12");
  assert.ok(network.stops.size > 1000);
});

test("stops are found ignoring case, accents and spaces", () => {
  assert.equal(findStop(network, "  bern   BAHNHOF ")?.id, "BE0000");
  assert.equal(findStop(network, "nowhere"), undefined);
});

test("prices by zones", () => {
  assert.equal(priceForZones(1), 4.6);
  assert.equal(priceForZones(2), 4.6);
  assert.equal(priceForZones(5), 11.4);
  assert.equal(priceForZones(9), 13.8);
  assert.throws(() => priceForZones(0), RangeError);
});

test("a quote counts the links of the shortest route", () => {
  const small = toNetwork({
    version: "test",
    stops: [
      { id: "A", name: "Alpha", zone: 100 },
      { id: "B", name: "Beta", zone: 100 },
      { id: "C", name: "Gamma", zone: 110 },
      { id: "D", name: "Delta", zone: 120 },
    ],
    links: [
      { from: "A", to: "B", line: "1", minutes: 2 },
      { from: "B", to: "C", line: "1", minutes: 2 },
      { from: "A", to: "C", line: "2", minutes: 5 },
    ],
  });
  assert.equal(quote(small, "alpha", "Gamma").hops, 1);
  assert.equal(quote(small, "Beta", "Beta").hops, 0);
  assert.throws(() => quote(small, "Alpha", "Omega"), { message: "unknown stop: Omega" });
  assert.throws(() => quote(small, "Alpha", "Delta"), { message: "no connection: Alpha - Delta" });
});
