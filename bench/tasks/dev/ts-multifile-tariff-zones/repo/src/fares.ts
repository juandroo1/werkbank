/**
 * Single ticket prices in CHF by the number of zones, as in the Libero tariff 2026. Two zones cost the same as one;
 * six zones and more are the all-zones ticket.
 */
const PRICES: readonly number[] = [4.6, 4.6, 6.8, 9.0, 11.4, 13.8];

export function priceForZones(zones: number): number {
  if (!Number.isInteger(zones) || zones < 1) {
    throw new RangeError(`invalid number of zones: ${zones}`);
  }
  return PRICES[Math.min(zones, PRICES.length) - 1];
}
