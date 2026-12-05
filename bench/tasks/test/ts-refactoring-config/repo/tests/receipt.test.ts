import { test } from "node:test";
import assert from "node:assert/strict";

import { formatMoney, priceWithVat, roundCash } from "../src/price.ts";
import { formatReceipt } from "../src/receipt.ts";

test("cash rounding", () => {
  assert.equal(roundCash(2.024), 2.0);
  assert.equal(roundCash(2.025), 2.05);
  assert.equal(roundCash(7.1), 7.1);
});

test("price with VAT", () => {
  assert.equal(priceWithVat(10), 10.8);
  assert.equal(priceWithVat(2.6), 2.8);
});

test("money", () => {
  assert.equal(formatMoney(12.3), "CHF 12.30");
});

test("receipt", () => {
  assert.equal(
    formatReceipt([
      { text: "Day pass", net: 12.6, quantity: 1 },
      { text: "Tram ticket", net: 2.6, quantity: 3 },
    ]),
    " 1 x Day pass                CHF 13.60\n" +
      " 3 x Tram ticket              CHF 8.40\n" +
      "--------------------------------------\n" +
      "Total                        CHF 22.00\n" +
      "incl. VAT 8.1 %\n",
  );
});
