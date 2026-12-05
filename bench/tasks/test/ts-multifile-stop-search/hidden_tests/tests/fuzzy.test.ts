import { test } from "node:test";
import assert from "node:assert/strict";

import { searchStops } from "../src/api.ts";
import { type Stop, loadStops } from "../src/data.ts";
import { buildIndex } from "../src/searchIndex.ts";

const index = buildIndex(loadStops(new URL("../data/stops.json", import.meta.url)));

// query, expected stop ids (default limit 10)
const cases: [string, string[]][] = [
  ["bahnhof bern", ["8500666", "8500001"]],
  ["Bern, Bahnhof", ["8500001", "8500666"]],
  ["Bahnof Bern", ["8500001"]],
  ["BÜMPLIZ", ["8500020", "8500022", "8500021"]],
  ["zyglogge", ["8500000"]],
  ["bahnhof wankdorf", ["8500011"]],
  ["konz, bahnhof", ["8501389", "8501553"]],
  ["steffisburg-dorf", ["8500853", "8501364"]],
  ["thun (kirche)", ["8500604", "8500312"]],
  ["fishermätteli", ["8500030"]],
  ["spitla", ["8501131", "8501575", "8501043", "8500986", "8500731", "8501110", "8501173", "8500600", "8500355", "8500643"]],
  ["bremgarten bahnhof", ["8501232", "8500101", "8500843"]],
  ["ber bah", ["8500666", "8500001"]],
  ["konolfingen muehleweg", ["8500453"]],
  ["Urtenen-Schönbühl", ["8500683", "8500174", "8501614", "8500139", "8501475", "8501152", "8501200", "8500934", "8500457", "8500173"]],
  ["biel bahnhofstrase", ["8501764"]],
];

for (const [query, ids] of cases) {
  test(`search ${JSON.stringify(query)}`, () => {
    assert.deepEqual(
      searchStops(index, query).map((stop) => stop.id),
      ids,
    );
  });
}

function stop(id: string, name: string, lines: number): Stop {
  return { id, name, municipality: "Test", lines: Array.from({ length: lines }, (_, i) => String(i + 1)) };
}

const small = buildIndex([
  stop("1", "Mühle", 1),
  stop("2", "Mühleweg", 5),
  stop("3", "Muhle West", 5),
  stop("4", "Mühle, Dorf", 2),
  stop("5", "Mühle Dorf", 2),
  stop("6", "Mulhe", 9),
  stop("7", "Dorf (Mühle)", 2),
  stop("8", "Mühlebach", 5),
  stop("9", "Ober-Mühle", 1),
]);

const ids = (query: string, limit?: number) => searchStops(small, query, limit).map((s) => s.id);

test("exact names come first, then prefix matches by lines, name and id, then typos", () => {
  // "Mulhe" has the most lines but only matches "muhle" with a typo
  assert.deepEqual(ids("muhle", 20), ["1", "3", "8", "2", "7", "4", "5", "9", "6"]);
  assert.deepEqual(ids("mulhe", 20), ["6", "3", "7", "4", "5", "1", "9"]);
});

test("words match in any order and punctuation counts as space", () => {
  assert.deepEqual(ids("dorf mühle"), ["7", "4", "5"]);
  assert.deepEqual(ids("Mühle,  Dorf"), ["4", "5", "7"]);
  assert.deepEqual(ids("ober mu"), ["9"]);
});

test("two query words may match the same name word", () => {
  assert.deepEqual(ids("mühlebach mü"), ["8"]);
  assert.deepEqual(ids("west mu"), ["3"]);
});

test("typos need at least four letters and match whole words only", () => {
  assert.deepEqual(ids("mhle"), ["3", "7", "4", "5", "1", "9"]);
  assert.deepEqual(ids("dorg"), ["7", "4", "5"]);
  assert.deepEqual(ids("dof"), []);
  assert.deepEqual(ids("mühlebac"), ["8"]);
  assert.deepEqual(ids("muehlebach"), ["8"]);
});

test("limit and empty queries", () => {
  assert.equal(ids("m", 3).length, 3);
  assert.equal(ids("m").length, 9);
  assert.deepEqual(ids(" ,.-/() "), []);
  assert.deepEqual(ids(""), []);
});
