import { config } from "./config.ts";

/** Rounds a cash amount to the smallest coin, e.g. 0.05; halves round up. */
export function roundCash(amount: number): number {
  const steps = Math.round((amount + Number.EPSILON) / config.roundTo);
  return Number((steps * config.roundTo).toFixed(2));
}

/** The gross price of a net price, rounded for cash. */
export function priceWithVat(net: number): number {
  return roundCash(net * (1 + config.vatRate));
}

/** "CHF 12.30" */
export function formatMoney(amount: number): string {
  return `${config.currency} ${amount.toFixed(2)}`;
}
