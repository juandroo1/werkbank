/** Node-style callback: an error, or null and the value. */
export type Callback<T> = (error: Error | null, value?: T) => void;

/** Where the network files come from: the file system in production, a map in tests. */
export interface CallbackSource {
  read(name: string, done: Callback<string>): void;
}
