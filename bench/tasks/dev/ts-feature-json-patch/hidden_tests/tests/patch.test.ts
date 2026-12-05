import { test } from "node:test";
import assert from "node:assert/strict";

import { applyPatch, PatchError, type Operation } from "../src/patch.ts";
import type { Json } from "../src/pointer.ts";

function patched(document: Json, patch: unknown[]): Json {
  return applyPatch(document, patch as Operation[]);
}

function fails(document: Json, patch: unknown[], index: number): void {
  const before = structuredClone(document);
  assert.throws(
    () => patched(document, patch),
    (error: unknown) => error instanceof PatchError && error.index === index,
  );
  assert.deepEqual(document, before);
}

test("RFC 6902 A.1, A.2, A.10, A.16: add", () => {
  assert.deepEqual(patched({ foo: "bar" }, [{ op: "add", path: "/baz", value: "qux" }]), { baz: "qux", foo: "bar" });
  assert.deepEqual(patched({ foo: ["bar", "baz"] }, [{ op: "add", path: "/foo/1", value: "qux" }]), { foo: ["bar", "qux", "baz"] });
  assert.deepEqual(patched({ foo: "bar" }, [{ op: "add", path: "/child", value: { grandchild: {} } }]), { foo: "bar", child: { grandchild: {} } });
  assert.deepEqual(patched({ foo: ["bar"] }, [{ op: "add", path: "/foo/-", value: ["abc", "def"] }]), { foo: ["bar", ["abc", "def"]] });
});

test("RFC 6902 A.3, A.4, A.5: remove and replace", () => {
  assert.deepEqual(patched({ baz: "qux", foo: "bar" }, [{ op: "remove", path: "/baz" }]), { foo: "bar" });
  assert.deepEqual(patched({ foo: ["bar", "qux", "baz"] }, [{ op: "remove", path: "/foo/1" }]), { foo: ["bar", "baz"] });
  assert.deepEqual(patched({ baz: "qux", foo: "bar" }, [{ op: "replace", path: "/baz", value: "boo" }]), { baz: "boo", foo: "bar" });
});

test("RFC 6902 A.6, A.7: move", () => {
  assert.deepEqual(
    patched({ foo: { bar: "baz", waldo: "fred" }, qux: { corge: "grault" } }, [{ op: "move", from: "/foo/waldo", path: "/qux/thud" }]),
    { foo: { bar: "baz" }, qux: { corge: "grault", thud: "fred" } },
  );
  assert.deepEqual(patched({ foo: ["all", "grass", "cows", "eat"] }, [{ op: "move", from: "/foo/1", path: "/foo/3" }]), {
    foo: ["all", "cows", "eat", "grass"],
  });
});

test("RFC 6902 A.8, A.9, A.11, A.12: test, extra members, missing parent", () => {
  const document = { baz: "qux", foo: ["a", 2, "c"] };
  assert.deepEqual(patched(document, [{ op: "test", path: "/baz", value: "qux" }, { op: "test", path: "/foo/1", value: 2 }]), document);
  fails({ baz: "qux" }, [{ op: "test", path: "/baz", value: "bar" }], 0);
  assert.deepEqual(patched({ foo: "bar" }, [{ op: "add", path: "/baz", value: "qux", xyz: 123 }]), { foo: "bar", baz: "qux" });
  fails({ foo: "bar" }, [{ op: "add", path: "/baz/bat", value: "qux" }], 0);
});

test("RFC 6902 A.14, A.15: escaping and types", () => {
  const document = { "/": 9, "~1": 10 };
  assert.deepEqual(patched(document, [{ op: "test", path: "/~01", value: 10 }]), document);
  fails(document, [{ op: "test", path: "/~01", value: "10" }], 0);
  assert.deepEqual(patched(document, [{ op: "replace", path: "/~1", value: 1 }]), { "/": 1, "~1": 10 });
  assert.deepEqual(patched({ "a~b": { "c/d": 1 } }, [{ op: "copy", from: "/a~0b/c~1d", path: "/e" }]), { "a~b": { "c/d": 1 }, e: 1 });
});

test("the whole document", () => {
  assert.deepEqual(patched({ a: 1 }, [{ op: "add", path: "", value: [1, 2] }]), [1, 2]);
  assert.equal(patched({ a: 1 }, [{ op: "replace", path: "", value: "x" }]), "x");
  fails({ a: 1 }, [{ op: "remove", path: "" }], 0);
  assert.deepEqual(patched([1, 2], [{ op: "test", path: "", value: [1, 2] }]), [1, 2]);
});

test("array indices", () => {
  assert.deepEqual(patched({ a: [1, 2] }, [{ op: "add", path: "/a/2", value: 3 }]), { a: [1, 2, 3] });
  fails({ a: [1, 2] }, [{ op: "add", path: "/a/3", value: 3 }], 0);
  fails({ a: [1, 2] }, [{ op: "add", path: "/a/01", value: 3 }], 0);
  fails({ a: [1, 2] }, [{ op: "replace", path: "/a/2", value: 3 }], 0);
  fails({ a: [1, 2] }, [{ op: "remove", path: "/a/-" }], 0);
  fails({ a: [1, 2] }, [{ op: "test", path: "/a/-", value: 2 }], 0);
  fails({ a: [1, 2] }, [{ op: "remove", path: "/a/x" }], 0);
  assert.deepEqual(patched({ a: [1, 2], b: [] }, [{ op: "move", from: "/a/0", path: "/b/-" }]), { a: [2], b: [1] });
});

test("move edge cases", () => {
  const document = { a: { b: { c: 1 } }, d: 2 };
  assert.deepEqual(patched(document, [{ op: "move", from: "/a", path: "/a" }]), document);
  fails(document, [{ op: "move", from: "/a", path: "/a/b/x" }], 0);
  fails(document, [{ op: "move", from: "/x", path: "/y" }], 0);
  assert.deepEqual(patched(document, [{ op: "move", from: "/a/b", path: "/ab" }]), { a: {}, ab: { c: 1 }, d: 2 });
});

test("test compares deeply", () => {
  const document = { a: { x: [1, { y: null }], z: true } };
  assert.deepEqual(patched(document, [{ op: "test", path: "/a", value: { z: true, x: [1, { y: null }] } }]), document);
  fails(document, [{ op: "test", path: "/a/x", value: [{ y: null }, 1] }], 0);
  fails(document, [{ op: "test", path: "/a/x/1", value: { y: null, w: 1 } }], 0);
  fails(document, [{ op: "test", path: "/a/x/1/y", value: false }], 0);
  fails({ a: [] }, [{ op: "test", path: "/a", value: {} }], 0);
  fails({ a: {} }, [{ op: "test", path: "/a", value: [] }], 0);
  fails({ a: 1 }, [{ op: "test", path: "/b", value: null }], 0);
});

test("errors carry the index and change nothing", () => {
  const document = { a: 1, list: [1, 2, 3] };
  fails(document, [{ op: "add", path: "/b", value: 2 }, { op: "remove", path: "/list/0" }, { op: "test", path: "/a", value: 2 }], 2);
  fails(document, [{ op: "add", path: "/b", value: 2 }, { op: "frobnicate", path: "/a" }], 1);
  fails(document, [{ op: "replace", path: "/c", value: 2 }], 0);
  fails(document, [{ op: "add", path: "a", value: 2 }], 0);
  fails(document, [{ op: "add", path: "/a/b", value: 2 }], 0);
  fails(document, [{ op: "remove", path: "/x" }], 0);
  fails(document, [{ op: "copy", from: "/x", path: "/y" }], 0);
});

test("the result shares nothing with the input", () => {
  const document: Json = { a: { b: [1] }, c: [{ d: 1 }] };
  const value: Json = { deep: [1, 2] };
  const patch: Operation[] = [{ op: "add", path: "/v", value }, { op: "copy", from: "/v", path: "/w" }];
  const result = applyPatch(document, patch) as { [key: string]: any };
  result.a.b.push(2);
  result.c[0].d = 2;
  result.v.deep.push(3);
  assert.deepEqual(document, { a: { b: [1] }, c: [{ d: 1 }] });
  assert.deepEqual(value, { deep: [1, 2] });
  assert.deepEqual(result.w, { deep: [1, 2] });
});
