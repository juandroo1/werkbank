/** The cache key of a stop: its name in lower case, words joined by "-", e.g. "bern-wankdorf-bahnhof". */
export function stopKey(name: string): string {
  return name.toLowerCase().replace(" ", "-");
}
