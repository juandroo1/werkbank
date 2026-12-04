import { test } from "node:test";
import assert from "node:assert/strict";

import * as configModule from "../src/config.ts";
import { type Settings, defaultSettings } from "../src/config.ts";
import { formatMoney, priceWithVat, roundCash } from "../src/price.ts";
import { formatReceipt } from "../src/receipt.ts";

const liechtenstein: Settings = { currency: "CHF", vatRate: 0.081, roundTo: 0.01 };
const euro: Settings = { currency: "EUR", vatRate: 0.2, roundTo: 0.01 };

test("default settings are frozen and the global object is gone", () => {
  assert.deepEqual({ ...defaultSettings }, { currency: "CHF", vatRate: 0.081, roundTo: 0.05 });
  assert.ok(Object.isFrozen(defaultSettings));
  assert.equal("config" in configModule, false);
});

test("functions use the settings they get", () => {
  assert.equal(roundCash(2.024, liechtenstein), 2.02);
  assert.equal(priceWithVat(10, euro), 12);
  assert.equal(priceWithVat(2.6, liechtenstein), 2.81);
  assert.equal(formatMoney(3, euro), "EUR 3.00");
});

test("the receipt passes the settings on", () => {
  assert.equal(
    formatReceipt([{ text: "Tageskarte", net: 10, quantity: 2 }], euro),
    " 2 x Tageskarte              EUR 24.00\n" +
      "--------------------------------------\n" +
      "Total                        EUR 24.00\n" +
      "incl. VAT 20.0 %\n",
  );
});

test("calls with different settings do not affect each other", () => {
  const before = formatReceipt([{ text: "Day pass", net: 12.6, quantity: 1 }]);
  formatReceipt([{ text: "Day pass", net: 12.6, quantity: 1 }], euro);
  priceWithVat(1, euro);
  assert.equal(formatReceipt([{ text: "Day pass", net: 12.6, quantity: 1 }]), before);
  assert.ok(before.includes("CHF 13.60"));
  assert.ok(before.endsWith("incl. VAT 8.1 %\n"));
});

test("defaults keep today's results", () => {
  assert.equal(priceWithVat(2.6), 2.8);
  assert.equal(roundCash(2.025), 2.05);
  assert.equal(formatMoney(12.3), "CHF 12.30");
});

test("the functions take the settings as an optional last parameter", () => {
  assert.equal(roundCash.length, 1);
  assert.equal(priceWithVat.length, 1);
  assert.equal(formatMoney.length, 1);
  assert.equal(formatReceipt.length, 1);
});
