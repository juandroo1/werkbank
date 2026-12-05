import { config } from "./config.ts";
import { formatMoney, priceWithVat } from "./price.ts";

export interface ReceiptLine {
  text: string;
  net: number;
  quantity: number;
}

/** The receipt as text: one line per item with the gross amount, then the total and the VAT rate. */
export function formatReceipt(lines: readonly ReceiptLine[]): string {
  let total = 0;
  const out: string[] = [];
  for (const line of lines) {
    const amount = priceWithVat(line.net) * line.quantity;
    total += amount;
    out.push(`${String(line.quantity).padStart(2)} x ${line.text.padEnd(20)} ${formatMoney(amount).padStart(12)}`);
  }
  out.push("-".repeat(38));
  out.push(`${"Total".padEnd(25)} ${formatMoney(total).padStart(12)}`);
  out.push(`incl. VAT ${(config.vatRate * 100).toFixed(1)} %`);
  return out.join("\n") + "\n";
}
