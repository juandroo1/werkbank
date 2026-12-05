import { TextBuffer } from "./buffer.ts";

/** Editing operations of the note editor. The cursor is a position between characters, 0 to text length. */
export class Editor {
  readonly buffer: TextBuffer;
  #cursor: number;
  readonly now: () => number;

  constructor(text = "", cursor = 0, now: () => number = Date.now) {
    this.buffer = new TextBuffer(text);
    this.now = now;
    this.#cursor = 0;
    this.moveTo(cursor);
  }

  get text(): string {
    return this.buffer.text;
  }

  get cursor(): number {
    return this.#cursor;
  }

  moveTo(position: number): void {
    if (!Number.isInteger(position) || position < 0 || position > this.buffer.length) {
      throw new RangeError(`position ${position} is outside the text`);
    }
    this.#cursor = position;
  }

  /** Inserts text at the cursor; the cursor ends after it. */
  type(text: string): void {
    if (text === "") {
      return;
    }
    this.buffer.insert(this.#cursor, text);
    this.#cursor += text.length;
  }

  /** Deletes the character before the cursor, if any. */
  backspace(): void {
    if (this.#cursor === 0) {
      return;
    }
    this.buffer.delete(this.#cursor - 1, 1);
    this.#cursor -= 1;
  }

  /** Replaces the text between from and to (from <= to) with `text`; the cursor ends after the new text. */
  replace(from: number, to: number, text: string): void {
    if (from > to) {
      throw new RangeError("from must not be after to");
    }
    this.buffer.delete(from, to - from);
    this.buffer.insert(from, text);
    this.#cursor = from + text.length;
  }
}
