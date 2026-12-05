/** Rows of a small CSV file with a header line; fields are separated by ";" and never quoted. */
export function parseCsv(text: string, file: string, columns: readonly string[]): Record<string, string>[] {
  const lines = text.split(/\r?\n/).filter((line) => line.trim() !== "");
  if (lines.length === 0) {
    throw new Error(`${file}: empty file`);
  }
  const header = lines[0].split(";").map((field) => field.trim());
  for (const column of columns) {
    if (!header.includes(column)) {
      throw new Error(`${file}: missing column ${column}`);
    }
  }
  return lines.slice(1).map((line, index) => {
    const fields = line.split(";").map((field) => field.trim());
    if (fields.length !== header.length) {
      throw new Error(`${file}: line ${index + 2}: expected ${header.length} fields, got ${fields.length}`);
    }
    return Object.fromEntries(header.map((name, i) => [name, fields[i]]));
  });
}
