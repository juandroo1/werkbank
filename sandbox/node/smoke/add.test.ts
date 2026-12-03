import { test } from "node:test";
import assert from "node:assert/strict";

import { add } from "./add.ts";

test("adds", () => {
  assert.equal(add(2, 2), 4);
});
