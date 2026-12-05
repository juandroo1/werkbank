import { Editor } from "./editor.ts";

/** Saves a note as JSON, e.g. {"text":"Hello","cursor":5}. */
export function save(editor: Editor): string {
  return JSON.stringify({ text: editor.text, cursor: editor.cursor });
}

/** Loads a note saved with `save`. */
export function load(json: string, now: () => number = Date.now): Editor {
  const data = JSON.parse(json) as { text: string; cursor: number };
  return new Editor(data.text, data.cursor, now);
}
