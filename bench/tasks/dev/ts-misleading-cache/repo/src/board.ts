import { TtlCache } from "./cache.ts";
import { stopKey } from "./keys.ts";

export interface Departure {
  line: string;
  destination: string;
  time: string;
}

/** Where departures come from: the timetable API. */
export interface DepartureFeed {
  departures(stop: string): Departure[];
}

const TEN_MINUTES = 10 * 60 * 1000;

/** The departure board: answers from the cache, asks the feed on a miss. */
export class Board {
  private readonly cache: TtlCache<Departure[]>;
  private readonly feed: DepartureFeed;

  constructor(feed: DepartureFeed, now: () => number = Date.now) {
    this.feed = feed;
    this.cache = new TtlCache(TEN_MINUTES, now);
  }

  /** Departures of a stop, as typed by the user or sent by the control centre. */
  board(stop: string): Departure[] {
    const key = stopKey(stop);
    const cached = this.cache.get(key);
    if (cached !== undefined) {
      return cached;
    }
    const fresh = this.feed.departures(stop.trim());
    this.cache.set(key, fresh);
    return fresh;
  }

  /** The control centre reports a delay at a stop: the next board call must ask the feed again. */
  reportDelay(stop: string): void {
    this.cache.invalidate(stopKey(stop));
  }
}
