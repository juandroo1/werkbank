// JSON Pointer (RFC 6901) for the settings documents.

export type Json = null | boolean | number | string | Json[] | { [key: string]: Json };

/** Splits a pointer into its reference tokens: "" is the whole document, "/a/0" is ["a", "0"]. */
export function parsePointer(pointer: string): string[] {
  if (pointer === "") {
    return [];
  }
  if (!pointer.startsWith("/")) {
    throw new SyntaxError(`invalid JSON pointer: ${pointer}`);
  }
  return pointer
    .slice(1)
    .split("/")
    .map((token) => token.replace(/~0/g, "~").replace(/~1/g, "/"));
}

/** The value a pointer refers to, or undefined if there is none. */
export function get(document: Json, pointer: string): Json | undefined {
  let current: Json | undefined = document;
  for (const token of parsePointer(pointer)) {
    if (Array.isArray(current)) {
      current = /^(0|[1-9][0-9]*)$/.test(token) ? current[Number(token)] : undefined;
    } else if (current !== null && typeof current === "object") {
      current = Object.hasOwn(current, token) ? current[token] : undefined;
    } else {
      return undefined;
    }
  }
  return current;
}
