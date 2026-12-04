# Replace the global config object by settings that are passed in

`src/config.ts` exports a mutable object `config`, and `price.ts` and `receipt.ts` read it. The kiosk for Liechtenstein
needs other settings in the same process, and tests that change `config` affect each other. Please refactor:

- `src/config.ts` exports `interface Settings { currency: string; vatRate: number; roundTo: number }` and
  `defaultSettings: Readonly<Settings>`, which is frozen (`Object.isFrozen`) and has today's values. It no longer
  exports `config`.
- Every function that used `config` gets a last parameter `settings: Settings = defaultSettings` and uses only that:
  `priceWithVat(net, settings?)`, `roundCash(amount, settings?)`, `formatMoney(amount, settings?)` and
  `formatReceipt(lines, settings?)`. The settings are passed on to the functions they call.
- No module keeps settings of its own; calls with different settings do not affect each other.

Without settings the results stay exactly as they are. The existing tests in `tests/` must keep passing unchanged.
Tests run with `tsc -p . && node --test`.
