// Text of one note in the club's note editor.

export class TextBuffer {
  #text: string;

  constructor(text = "") {
    this.#text = text;
  }

  get text(): string {
    return this.#text;
  }

  get length(): number {
    return this.#text.length;
  }

  insert(position: number, text: string): void {
    this.#check(position);
    this.#text = this.#text.slice(0, position) + text + this.#text.slice(position);
  }

  /** Removes `length` characters from `position` and returns them. */
  delete(position: number, length: number): string {
    this.#check(position);
    this.#check(position + length);
    const removed = this.#text.slice(position, position + length);
    this.#text = this.#text.slice(0, position) + this.#text.slice(position + length);
    return removed;
  }

  #check(position: number): void {
    if (!Number.isInteger(position) || position < 0 || position > this.#text.length) {
      throw new RangeError(`position ${position} is outside the text`);
    }
  }
}
