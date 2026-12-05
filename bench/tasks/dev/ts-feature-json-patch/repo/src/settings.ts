import { get, type Json } from "./pointer.ts";

/** Club settings, stored as one JSON document. */
export const defaults: Json = {
  club: { name: "TC Bümpliz", founded: 1931 },
  courts: [{ id: 1, surface: "clay" }, { id: 2, surface: "clay" }],
  fees: { adult: 380, junior: 150 },
};

export function setting(document: Json, pointer: string): Json | undefined {
  return get(document, pointer);
}
