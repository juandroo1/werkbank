// Cache for the departure board: holds the departures of the most recently requested stops for a short time.

export interface CacheOptions {
  /** Maximum number of entries, an integer of at least 1. */
  capacity: number;
  /** Lifetime of an entry in milliseconds, at least 1. An entry set at time t is valid while now < t + ttlMs. */
  ttlMs: number;
  /** Clock in milliseconds; Date.now by default. */
  now?: () => number;
}

interface Entry<V> {
  value: V;
  expires: number;
}

/**
 * LRU cache with a time to live. Values may be anything, also undefined or null.
 *
 * - get(key) returns the value of a valid entry and makes it the most recently used one. An expired entry counts as
 *   missing and is removed.
 * - set(key, value) stores the value with a new lifetime and makes it the most recently used entry. If the cache then
 *   holds more than `capacity` entries, expired entries are removed first; if that is not enough, the least recently
 *   used entry is removed.
 * - has(key) tells whether a valid entry exists, without changing the order.
 * - delete(key) removes an entry and tells whether a valid one existed.
 * - size and keys() only count valid entries; keys() goes from the least to the most recently used.
 */
export class TtlCache<K, V> {
  readonly #entries = new Map<K, Entry<V>>();
  readonly #capacity: number;
  readonly #ttlMs: number;
  readonly #now: () => number;

  constructor(options: CacheOptions) {
    if (!(options.capacity >= 1) || !(options.ttlMs >= 1)) {
      throw new RangeError("capacity and ttlMs must be at least 1");
    }
    this.#capacity = options.capacity;
    this.#ttlMs = options.ttlMs;
    this.#now = options.now ?? Date.now;
  }

  get(key: K): V | undefined {
    const entry = this.#entries.get(key);
    if (entry === undefined) {
      return undefined;
    }
    if (this.#now() > entry.expires) {
      this.#entries.delete(key);
      return undefined;
    }
    this.#entries.delete(key);
    this.#entries.set(key, entry);
    return entry.value;
  }

  set(key: K, value: V): void {
    this.#entries.set(key, { value, expires: this.#now() + this.#ttlMs });
    while (this.#entries.size > this.#capacity) {
      const oldest = this.#entries.keys().next().value as K;
      this.#entries.delete(oldest);
    }
  }

  has(key: K): boolean {
    return this.get(key) !== undefined;
  }

  delete(key: K): boolean {
    const valid = this.has(key);
    this.#entries.delete(key);
    return valid;
  }

  get size(): number {
    return this.#entries.size;
  }

  keys(): K[] {
    return [...this.#entries.keys()];
  }
}
