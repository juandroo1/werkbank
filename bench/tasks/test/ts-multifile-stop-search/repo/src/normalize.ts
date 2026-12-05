/** The form of names and queries that the search compares. */
export function normalize(text: string): string {
  return text.trim().toLowerCase();
}
