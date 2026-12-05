import { test } from "node:test";
import assert from "node:assert/strict";

import { CycleError, executionOrder, type Job, UnknownJobError } from "../src/jobs.ts";

function job(name: string, priority: number, ...dependsOn: string[]): Job {
  return { name, priority, dependsOn };
}

function cycleOf(jobs: Job[]): string[] {
  try {
    executionOrder(jobs);
  } catch (error) {
    assert.ok(error instanceof CycleError);
    assert.ok(error instanceof Error);
    return error.cycle;
  }
  assert.fail("expected a CycleError");
}

test("a ready job with a high priority goes first", () => {
  assert.deepEqual(executionOrder([job("a", 9), job("c", 5), job("d", 1), job("b", 8, "a")]), ["a", "b", "c", "d"]);
  assert.deepEqual(
    executionOrder([job("export", 1), job("backup", 3), job("report", 10, "backup", "export"), job("mail", 2)]),
    ["backup", "mail", "export", "report"],
  );
});

test("equal priorities go by name, compared with <", () => {
  assert.deepEqual(executionOrder([job("beta", 1), job("alpha", 1), job("Zeta", 1)]), ["Zeta", "alpha", "beta"]);
  assert.deepEqual(executionOrder([job("b2", 0, "a"), job("b1", 0, "a"), job("a", 0)]), ["a", "b1", "b2"]);
});

test("negative and fractional priorities", () => {
  assert.deepEqual(executionOrder([job("low", -1), job("mid", 0.5), job("high", 0.75)]), ["high", "mid", "low"]);
});

test("the input order does not matter", () => {
  const jobs = [
    job("backup", 5),
    job("invoices", 7, "backup"),
    job("newsletter", 3, "invoices", "members"),
    job("members", 7),
    job("cleanup", 1, "backup", "backup"),
    job("stats", 7, "members"),
  ];
  const expected = ["members", "stats", "backup", "invoices", "newsletter", "cleanup"];
  for (let shift = 0; shift < jobs.length; shift++) {
    const rotated = [...jobs.slice(shift), ...jobs.slice(0, shift)];
    assert.deepEqual(executionOrder(rotated), expected);
    assert.deepEqual(executionOrder([...rotated].reverse()), expected);
  }
});

test("no jobs", () => {
  assert.deepEqual(executionOrder([]), []);
});

test("an unknown dependency is an error", () => {
  assert.throws(
    () => executionOrder([job("backup", 1), job("invoices", 2, "backup", "bakup")]),
    (error: unknown) => error instanceof UnknownJobError && error.job === "invoices" && error.dependency === "bakup",
  );
});

test("a job that depends on itself", () => {
  assert.deepEqual(cycleOf([job("a", 1, "a"), job("b", 1)]), ["a", "a"]);
});

test("the cycle lists only its own jobs, from the alphabetically first", () => {
  assert.deepEqual(cycleOf([job("x", 9, "b"), job("a", 1, "c"), job("c", 1, "b"), job("b", 1, "a"), job("d", 5)]), ["a", "c", "b", "a"]);
  assert.deepEqual(cycleOf([job("m", 1, "k"), job("k", 1, "z"), job("z", 1, "m"), job("after", 1, "z")]), ["k", "z", "m", "k"]);
  assert.deepEqual(cycleOf([job("q", 1), job("p", 1, "q", "r"), job("r", 1, "s"), job("s", 1, "p")]), ["p", "r", "s", "p"]);
});

test("the error message names the cycle", () => {
  assert.throws(() => executionOrder([job("a", 1, "b"), job("b", 1, "a")]), /a -> b -> a/);
});
