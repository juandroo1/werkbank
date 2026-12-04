/** Fetches one page of items: `limit` items starting at item number `offset` (0-based). */
export type FetchPage<T> = (offset: number, limit: number) => Promise<T[]>;

function checkLimit(limit: number): void {
  if (!Number.isInteger(limit) || limit < 1) {
    throw new RangeError(`invalid page size: ${limit}`);
  }
}

/** All items, page by page, until a page is not full. */
export async function fetchAll<T>(fetchPage: FetchPage<T>, limit: number): Promise<T[]> {
  checkLimit(limit);
  const items: T[] = [];
  let offset = 0;
  for (;;) {
    const page = await fetchPage(offset, limit);
    items.push(...page);
    if (page.length < limit) {
      return items;
    }
    offset += page.length + 1;
  }
}

/** Number of pages for `total` items, for the progress bar. */
export function pageCount(total: number, limit: number): number {
  checkLimit(limit);
  if (!Number.isInteger(total) || total < 0) {
    throw new RangeError(`invalid total: ${total}`);
  }
  return Math.floor(total / limit) + 1;
}
