import { test } from "node:test";
import assert from "node:assert/strict";

import { Editor } from "../src/editor.ts";
import { load, save } from "../src/storage.ts";

function setup(text = "", cursor = 0) {
  let time = 0;
  const now = () => time;
  return { editor: new Editor(text, cursor, now), now, wait: (ms: number) => (time += ms) };
}

function typeEach(editor: Editor, wait: (ms: number) => void, characters: string) {
  for (const character of characters) {
    editor.type(character);
    wait(100);
  }
}

test("nothing to undo", () => {
  const { editor } = setup("abc", 3);
  assert.equal(editor.canUndo, false);
  assert.equal(editor.canRedo, false);
  assert.equal(editor.undo(), false);
  assert.equal(editor.redo(), false);
  editor.type("");
  editor.moveTo(0);
  editor.backspace();
  assert.equal(editor.canUndo, false);
  assert.equal(editor.text, "abc");
});

test("typing is grouped and undone at once", () => {
  const { editor, wait } = setup();
  typeEach(editor, wait, "Hallo");
  assert.equal(editor.undo(), true);
  assert.equal(editor.text, "");
  assert.equal(editor.cursor, 0);
  assert.equal(editor.redo(), true);
  assert.equal(editor.text, "Hallo");
  assert.equal(editor.cursor, 5);
});

test("a pause of one second starts a new step", () => {
  const { editor, wait } = setup();
  editor.type("Ha");
  wait(999);
  editor.type("ll");
  wait(1000);
  editor.type("o");
  editor.undo();
  assert.equal(editor.text, "Hall");
  editor.undo();
  assert.equal(editor.text, "");
});

test("moving the cursor ends a group, even to the same place", () => {
  const { editor, wait } = setup();
  typeEach(editor, wait, "ab");
  editor.moveTo(2);
  typeEach(editor, wait, "cd");
  editor.moveTo(0);
  typeEach(editor, wait, "X");
  assert.equal(editor.text, "Xabcd");
  editor.undo();
  assert.equal(editor.text, "abcd");
  assert.equal(editor.cursor, 0);
  editor.undo();
  assert.equal(editor.text, "ab");
  assert.equal(editor.cursor, 2);
});

test("a line break starts a new step", () => {
  const { editor, wait } = setup();
  typeEach(editor, wait, "ab");
  editor.type("\n");
  editor.undo();
  assert.equal(editor.text, "ab");
  editor.undo();
  assert.equal(editor.text, "");
});

test("backspaces are grouped, separately from typing", () => {
  const { editor, wait } = setup();
  typeEach(editor, wait, "Hello");
  editor.backspace();
  wait(200);
  editor.backspace();
  wait(200);
  editor.backspace();
  assert.equal(editor.text, "He");
  editor.undo();
  assert.equal(editor.text, "Hello");
  assert.equal(editor.cursor, 5);
  editor.redo();
  assert.equal(editor.text, "He");
  assert.equal(editor.cursor, 2);
  editor.undo();
  editor.undo();
  assert.equal(editor.text, "");
});

test("typing after backspaces is a new step", () => {
  const { editor, wait } = setup("Platz 2", 7);
  editor.backspace();
  wait(100);
  editor.type("3");
  editor.undo();
  assert.equal(editor.text, "Platz ");
  editor.undo();
  assert.equal(editor.text, "Platz 2");
  assert.equal(editor.cursor, 7);
});

test("replace is one step and restores the cursor", () => {
  const { editor } = setup("Training am Dienstag", 3);
  editor.replace(12, 20, "Mittwoch");
  editor.type("!");
  editor.undo();
  assert.equal(editor.text, "Training am Mittwoch");
  editor.undo();
  assert.equal(editor.text, "Training am Dienstag");
  assert.equal(editor.cursor, 3);
  editor.redo();
  assert.equal(editor.text, "Training am Mittwoch");
  assert.equal(editor.cursor, 20);
});

test("undo puts the cursor where it was before the step", () => {
  const { editor, wait } = setup("abc", 0);
  editor.moveTo(1);
  typeEach(editor, wait, "XY");
  editor.moveTo(0);
  editor.undo();
  assert.equal(editor.text, "abc");
  assert.equal(editor.cursor, 1);
});

test("a new step discards the redo steps", () => {
  const { editor, wait } = setup();
  typeEach(editor, wait, "one");
  wait(2000);
  typeEach(editor, wait, "two");
  editor.undo();
  assert.equal(editor.canRedo, true);
  editor.type("3");
  assert.equal(editor.canRedo, false);
  assert.equal(editor.redo(), false);
  editor.undo();
  editor.undo();
  assert.equal(editor.text, "");
});

test("the history keeps 100 steps", () => {
  const { editor, wait } = setup();
  for (let i = 0; i < 150; i++) {
    editor.type(String.fromCharCode(65 + (i % 26)));
    wait(1000);
  }
  let undone = 0;
  while (editor.undo()) {
    undone++;
  }
  assert.equal(undone, 100);
  assert.equal(editor.text.length, 50);
  assert.equal(editor.text, "ABCDEFGHIJKLMNOPQRSTUVWXYZABCDEFGHIJKLMNOPQRSTUVWX");
});

test("history survives save and load", () => {
  const { editor, now, wait } = setup();
  typeEach(editor, wait, "Hallo");
  editor.moveTo(0);
  typeEach(editor, wait, "> ");
  editor.replace(2, 7, "Tschau");
  editor.undo();
  const json = save(editor);
  const data = JSON.parse(json);
  assert.equal(data.version, 2);
  assert.equal(data.text, "> Hallo");
  assert.equal(data.cursor, 2);

  const copy = load(json, now);
  assert.equal(copy.canRedo, true);
  copy.redo();
  assert.equal(copy.text, "> Tschau");
  copy.undo();
  copy.undo();
  assert.equal(copy.text, "Hallo");
  assert.equal(copy.cursor, 0);
  copy.undo();
  assert.equal(copy.text, "");
  assert.equal(copy.canUndo, false);
});

test("loading closes an open group", () => {
  const { editor, now, wait } = setup();
  typeEach(editor, wait, "ab");
  const copy = load(save(editor), now);
  copy.type("c");
  copy.undo();
  assert.equal(copy.text, "ab");
  copy.undo();
  assert.equal(copy.text, "");
});

test("old notes still load", () => {
  const editor = load('{"text":"Platz 3","cursor":5}');
  assert.equal(editor.text, "Platz 3");
  assert.equal(editor.cursor, 5);
  assert.equal(editor.canUndo, false);
  editor.type("x");
  assert.equal(editor.undo(), true);
  assert.equal(editor.text, "Platz 3");
});

test("other versions are rejected", () => {
  assert.throws(() => load('{"version":3,"text":"x","cursor":0}'), { message: /unsupported note version 3/ });
  assert.throws(() => load('{"version":1,"text":"x","cursor":0}'), { message: /unsupported note version 1/ });
});

test("a note edited by hand loads without history", () => {
  const { editor, now, wait } = setup();
  typeEach(editor, wait, "Hallo");
  editor.replace(0, 5, "Tschau");
  editor.undo();
  const data = JSON.parse(save(editor));
  data.text = "Hello";
  const copy = load(JSON.stringify(data), now);
  assert.equal(copy.text, "Hello");
  assert.equal(copy.cursor, data.cursor);
  assert.equal(copy.canUndo, false);
  assert.equal(copy.canRedo, false);
  assert.equal(copy.undo(), false);
  assert.equal(copy.redo(), false);
});

test("a note that still fits keeps its history", () => {
  const { editor, now, wait } = setup();
  typeEach(editor, wait, "Hallo");
  wait(2_000);
  typeEach(editor, wait, " Welt");
  editor.undo();
  const copy = load(save(editor), now);
  assert.equal(copy.canUndo, true);
  assert.equal(copy.canRedo, true);
  copy.redo();
  assert.equal(copy.text, "Hallo Welt");
});
