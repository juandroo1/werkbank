import { test } from "node:test";
import assert from "node:assert/strict";

import { defaults, setting } from "../src/settings.ts";
import { parsePointer } from "../src/pointer.ts";

test("read settings", () => {
  assert.equal(setting(defaults, "/club/name"), "TC Bümpliz");
  assert.equal(setting(defaults, "/courts/1/surface"), "clay");
  assert.equal(setting(defaults, "/fees/family"), undefined);
  assert.deepEqual(setting(defaults, ""), defaults);
});

test("pointer syntax", () => {
  assert.deepEqual(parsePointer("/a/b"), ["a", "b"]);
  assert.throws(() => parsePointer("a/b"), SyntaxError);
});
