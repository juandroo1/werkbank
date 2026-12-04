/** A tram or bus stop on the departure board. */
export interface Stop {
  id: string;
  name: string;
  line: number;
  platform?: string;
}
