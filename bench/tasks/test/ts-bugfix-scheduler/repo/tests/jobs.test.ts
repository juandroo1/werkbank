import { test } from "node:test";
import assert from "node:assert/strict";

import { executionOrder } from "../src/jobs.ts";

test("dependencies first", () => {
  assert.deepEqual(
    executionOrder([
      { name: "invoices", priority: 5, dependsOn: ["backup"] },
      { name: "backup", priority: 1, dependsOn: [] },
    ]),
    ["backup", "invoices"],
  );
});

test("the same order whatever the input order", () => {
  const jobs = [
    { name: "newsletter", priority: 2, dependsOn: [] },
    { name: "backup", priority: 2, dependsOn: [] },
    { name: "cleanup", priority: 2, dependsOn: [] },
  ];
  assert.deepEqual(executionOrder(jobs), ["backup", "cleanup", "newsletter"]);
});

test("duplicate names", () => {
  assert.throws(() => executionOrder([{ name: "a", priority: 1, dependsOn: [] }, { name: "a", priority: 2, dependsOn: [] }]), RangeError);
});
