import { test } from "node:test";
import assert from "node:assert/strict";

import { Editor } from "../src/editor.ts";
import { load, save } from "../src/storage.ts";

test("typing and deleting", () => {
  const editor = new Editor();
  editor.type("Training");
  editor.type(" Dienstag");
  editor.backspace();
  assert.equal(editor.text, "Training Diensta");
  editor.moveTo(0);
  editor.backspace();
  assert.equal(editor.cursor, 0);
});

test("replace", () => {
  const editor = new Editor("Training am Dienstag", 0);
  editor.replace(12, 20, "Mittwoch");
  assert.equal(editor.text, "Training am Mittwoch");
  assert.equal(editor.cursor, 20);
});

test("save and load", () => {
  const editor = new Editor("Platz 3", 5);
  const copy = load(save(editor));
  assert.equal(copy.text, "Platz 3");
  assert.equal(copy.cursor, 5);
});
