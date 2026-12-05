import { test } from "node:test";
import assert from "node:assert/strict";

import { firstYearFee } from "../src/billing.ts";
import { parseDate } from "../src/calendar.ts";

test("joining on the first of January pays the whole year", () => {
  assert.equal(firstYearFee(380, "2026-01-01"), 380);
});

test("joining on the first of a month", () => {
  assert.equal(firstYearFee(360, "2026-07-01"), 180);
});

test("joining at the end of March", () => {
  assert.equal(firstYearFee(372, "2026-03-31"), 280);
});

test("dates", () => {
  assert.deepEqual(parseDate("2026-01-15"), { year: 2026, month: 1, day: 15 });
  assert.throws(() => parseDate("15.01.2026"), RangeError);
});
